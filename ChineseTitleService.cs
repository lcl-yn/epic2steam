using System.Text.Json;
using System.Text.RegularExpressions;

namespace Epic2Steam;

internal static class ChineseTitleService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly Regex ChineseRegex = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);

    public static async Task ApplyAsync(
        AppConfig config,
        List<EpicGame> games,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        if (!config.PreferChineseTitles || games.Count == 0)
        {
            return;
        }

        var mapping = LoadProductMapping(config.EpicDataDir);
        var cache = LoadCache();
        var updated = 0;
        using var gate = new SemaphoreSlim(6);

        var tasks = games.Select(async game =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                var chinese = await ResolveChineseTitleAsync(game, mapping, cache, cancellationToken);
                if (string.IsNullOrWhiteSpace(chinese))
                {
                    return;
                }

                game.Title = chinese;
                Interlocked.Increment(ref updated);
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);
        SaveCache(cache);
        log?.Invoke($"已优先使用中文标题: {updated}/{games.Count}");
    }

    private static async Task<string?> ResolveChineseTitleAsync(
        EpicGame game,
        Dictionary<string, string> mapping,
        Dictionary<string, string> cache,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"{game.NamespaceId}:{game.ItemId}";
        if (cache.TryGetValue(cacheKey, out var cached))
        {
            cached = CleanTitle(cached);
            if (IsUsableChineseTitle(cached))
            {
                cache[cacheKey] = cached;
                return cached;
            }
        }

        foreach (var slug in ResolveSlugs(game, mapping))
        {
            var title = await FetchChineseTitleAsync(slug, cancellationToken);
            if (!string.IsNullOrWhiteSpace(title))
            {
                cache[cacheKey] = title;
                return title;
            }
        }

        return null;
    }

    private static IEnumerable<string> ResolveSlugs(EpicGame game, Dictionary<string, string> mapping)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in new[] { game.NamespaceId, game.ProductId, game.ItemId })
        {
            if (!string.IsNullOrWhiteSpace(key) && mapping.TryGetValue(key, out var mapped) && seen.Add(mapped))
            {
                yield return mapped;
            }
        }

        var slug = Slugify(game.Title);
        if (!string.IsNullOrWhiteSpace(slug) && seen.Add(slug))
        {
            yield return slug;
        }
    }

    private static async Task<string?> FetchChineseTitleAsync(string slug, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://store-content.ak.epicgames.com/api/zh-CN/content/products/{Uri.EscapeDataString(slug)}";
            using var response = await Http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return ExtractChineseTitle(doc.RootElement);
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractChineseTitle(JsonElement root)
    {
        var rootTitle = CleanTitle(GetString(root, "_title"));
        if (ContainsChinese(rootTitle))
        {
            return rootTitle;
        }

        if (!root.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        JsonElement? home = null;
        foreach (var page in pages.EnumerateArray())
        {
            if (page.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (GetString(page, "_slug") == "home" || GetString(page, "type") == "productHome")
            {
                home = page;
                break;
            }
        }

        home ??= pages.GetArrayLength() > 0 ? pages[0] : null;
        if (home is not { ValueKind: JsonValueKind.Object } pageEl
            || !pageEl.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var navTitle = CleanTitle(GetString(data, "navTitle"));
        if (IsUsableChineseTitle(navTitle))
        {
            return navTitle;
        }

        return null;
    }

    private static bool IsUsableChineseTitle(string title)
    {
        if (!ContainsChinese(title))
        {
            return false;
        }

        if (title.StartsWith("关于", StringComparison.Ordinal)
            || title.Contains("Epic游戏商城", StringComparison.Ordinal)
            || title.Contains("现已登陆", StringComparison.Ordinal)
            || title.Contains('！')
            || title.Contains('。'))
        {
            return false;
        }

        return title.Length <= 40;
    }

    private static string CleanTitle(string title)
    {
        var value = title.Trim().Replace("《", "").Replace("》", "").Trim();

        var pipe = value.IndexOf('|');
        if (pipe > 0)
        {
            value = value[..pipe].Trim();
        }

        return value;
    }

    private static bool ContainsChinese(string? text) =>
        !string.IsNullOrWhiteSpace(text) && ChineseRegex.IsMatch(text);

    private static Dictionary<string, string> LoadProductMapping(string epicDataDir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(epicDataDir, @"cache\prod\product-mapping-cache.json");
        if (!File.Exists(file))
        {
            return map;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (!doc.RootElement.TryGetProperty("mapping", out var mapping) || mapping.ValueKind != JsonValueKind.Object)
        {
            return map;
        }

        foreach (var prop in mapping.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                map[prop.Name] = prop.Value.GetString() ?? "";
            }
        }

        return map;
    }

    private static Dictionary<string, string> LoadCache()
    {
        var path = CachePath;
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
                   ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void SaveCache(Dictionary<string, string> cache)
    {
        File.WriteAllText(CachePath, JsonSerializer.Serialize(cache, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string CachePath => Path.Combine(AppContext.BaseDirectory, "chinese-titles.json");

    private static string Slugify(string title)
    {
        return Regex.Replace(title.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
    }

    private static string GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 Epic2Steam/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return client;
    }
}
