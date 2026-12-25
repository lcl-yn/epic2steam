using System.Text.Json;
using System.Text.RegularExpressions;

namespace Epic2Steam;

internal static class EpicLibrary
{
    public static List<EpicGame> LoadGames(AppConfig config, Action<string>? log = null)
    {
        if (!Directory.Exists(config.EpicDataDir))
        {
            throw new DirectoryNotFoundException("找不到 Epic 数据目录: " + config.EpicDataDir);
        }

        var catalog = LoadCatalog(config.EpicDataDir);
        var artBySlug = LoadArtCache(config.EpicDataDir);
        var productMapping = LoadProductMapping(config.EpicDataDir);
        var installs = LoadInstalls(config.EpicDataDir);
        var libraryItems = LoadLibraryItems(config.EpicDataDir);

        if (libraryItems.Count == 0)
        {
            throw new InvalidOperationException("没有读到 Epic 游戏库。请先打开并登录 Epic Games Launcher，再重新导入。");
        }

        var games = new List<EpicGame>();
        var titleCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in libraryItems)
        {
            if (!IsLibraryGame(item, catalog))
            {
                continue;
            }

            var installKey = $"{item.NamespaceId}:{item.ItemId}:{item.AppName}";
            if (!config.IncludeUninstalled && !installs.ContainsKey(installKey))
            {
                continue;
            }

            titleCounts[item.Title] = titleCounts.GetValueOrDefault(item.Title) + 1;
            games.Add(item);
        }

        var usedTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<EpicGame>();
        foreach (var game in games)
        {
            var title = game.Title;
            if (titleCounts[game.Title] > 1)
            {
                var shortId = game.AppName.Length > 8 ? game.AppName[..8] : game.AppName;
                title = $"{game.Title} [{shortId}]";
            }

            if (!usedTitles.Add(title))
            {
                continue;
            }

            game.Title = title;
            game.Installed = installs.ContainsKey($"{game.NamespaceId}:{game.ItemId}:{game.AppName}");
            FillArtwork(game, catalog, artBySlug, productMapping);
            result.Add(game);
        }

        foreach (var install in installs.Values)
        {
            var key = $"{install.NamespaceId}:{install.ItemId}:{install.AppName}";
            if (result.Any(g => $"{g.NamespaceId}:{g.ItemId}:{g.AppName}" == key))
            {
                continue;
            }

            FillArtwork(install, catalog, artBySlug, productMapping);
            result.Add(install);
        }

        log?.Invoke($"读取到 {result.Count} 个 Epic 游戏（已安装 {result.Count(g => g.Installed)}，未下载 {result.Count(g => !g.Installed)}）");
        return result.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void FillArtwork(
        EpicGame game,
        Dictionary<string, CatalogItem> catalog,
        Dictionary<string, ArtEntry> artBySlug,
        Dictionary<string, string> productMapping)
    {
        if (catalog.TryGetValue(game.ItemId, out var catalogItem))
        {
            AssignImage(game, catalogItem.Images, portrait: true, "DieselGameBoxTall", "OfferImageTall", "Thumbnail");
            AssignImage(game, catalogItem.Images, portrait: false, "DieselGameBox", "OfferImageWide", "DieselGameBoxWide", "featuredMedia");
            var logo = catalogItem.Images.FirstOrDefault(image => IsLogo(image.Type));
            if (logo != null)
            {
                game.LogoUrl = logo.Url;
            }
        }

        var slug = "";
        if (!string.IsNullOrWhiteSpace(game.ProductId) && productMapping.TryGetValue(game.ProductId, out var mapped))
        {
            slug = mapped;
        }

        if (string.IsNullOrWhiteSpace(slug))
        {
            slug = Slugify(game.Title);
        }

        if (artBySlug.TryGetValue(slug, out var art))
        {
            game.PortraitUrl ??= art.PortraitUrl;
            game.LandscapeUrl ??= art.LandscapeUrl;
            game.LogoUrl ??= art.LogoUrl;
        }
    }

    private static List<EpicGame> LoadLibraryItems(string epicDataDir)
    {
        var result = new List<EpicGame>();
        var accountRoot = Path.Combine(epicDataDir, @"cache\prod\account");
        if (!Directory.Exists(accountRoot))
        {
            return result;
        }

        foreach (var dir in Directory.GetDirectories(accountRoot))
        {
            var file = Path.Combine(dir, "library-cache.json");
            if (!File.Exists(file))
            {
                continue;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("appId", out var appId)
                    || appId.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var game = new EpicGame
                {
                    Title = GetString(item, "title"),
                    NamespaceId = GetString(appId, "namespaceId"),
                    ItemId = GetString(appId, "itemId"),
                    AppName = GetString(appId, "appName"),
                    ProductId = GetString(item, "productId")
                };

                if (string.IsNullOrWhiteSpace(game.Title) || string.IsNullOrWhiteSpace(game.AppName))
                {
                    continue;
                }

                var owned = !item.TryGetProperty("owned", out var ownedEl) || ownedEl.ValueKind != JsonValueKind.False;
                var recordType = GetString(item, "recordType");
                if (!owned || (!string.IsNullOrWhiteSpace(recordType) && recordType != "APPLICATION"))
                {
                    continue;
                }

                result.Add(game);
            }
        }

        return result;
    }

    private static Dictionary<string, CatalogItem> LoadCatalog(string epicDataDir)
    {
        var map = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(epicDataDir, @"cache\prod\catalog-cache.json");
        if (!File.Exists(file))
        {
            return map;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Object)
        {
            return map;
        }

        foreach (var prop in items.EnumerateObject())
        {
            var node = prop.Value;
            if (node.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (node.TryGetProperty("item", out var inner) && inner.ValueKind == JsonValueKind.Object)
            {
                node = inner;
            }

            var catalogItem = new CatalogItem
            {
                Id = GetString(node, "id"),
                Title = GetString(node, "title")
            };

            if (node.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
            {
                foreach (var cat in cats.EnumerateArray())
                {
                    var path = GetString(cat, "path");
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        catalogItem.Categories.Add(path);
                    }
                }
            }

            catalogItem.HasMainGame = node.TryGetProperty("mainGameItem", out var main) && main.ValueKind == JsonValueKind.Object;

            if (node.TryGetProperty("keyImages", out var images) && images.ValueKind == JsonValueKind.Array)
            {
                foreach (var image in images.EnumerateArray())
                {
                    catalogItem.Images.Add(new CatalogImage
                    {
                        Type = GetString(image, "type"),
                        Url = GetString(image, "url"),
                        Md5 = GetString(image, "md5")
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(catalogItem.Id))
            {
                map[catalogItem.Id] = catalogItem;
            }

            map[prop.Name] = catalogItem;
        }

        return map;
    }

    private static Dictionary<string, ArtEntry> LoadArtCache(string epicDataDir)
    {
        var map = new Dictionary<string, ArtEntry>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(epicDataDir, @"cache\prod\product-art-cache.json");
        if (!File.Exists(file))
        {
            return map;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Object)
        {
            return map;
        }

        foreach (var prop in entries.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object
                || !prop.Value.TryGetProperty("art", out var art)
                || art.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var slug = GetString(art, "slug");
            if (string.IsNullOrWhiteSpace(slug))
            {
                var key = prop.Name;
                var colon = key.IndexOf(':');
                slug = colon >= 0 ? key[(colon + 1)..] : key;
            }

            map[slug] = new ArtEntry
            {
                PortraitUrl = GetString(art, "portraitUrl"),
                LandscapeUrl = GetString(art, "landscapeUrl"),
                LogoUrl = GetString(art, "logoUrl")
            };
        }

        return map;
    }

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

    private static Dictionary<string, EpicGame> LoadInstalls(string epicDataDir)
    {
        var latest = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(epicDataDir, "installations.jsonl");
        var result = new Dictionary<string, EpicGame>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(file))
        {
            return result;
        }

        foreach (var line in File.ReadLines(file))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement.Clone();
            var installationId = GetString(root, "installationId");
            if (string.IsNullOrWhiteSpace(installationId))
            {
                continue;
            }

            latest[installationId] = root;
        }

        foreach (var root in latest.Values)
        {
            if (root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
            {
                continue;
            }

            if (!root.TryGetProperty("complete", out var complete) || complete.ValueKind != JsonValueKind.True)
            {
                continue;
            }

            var dir = GetString(root, "dir");
            var exe = GetString(root, "launchExecutable");
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || string.IsNullOrWhiteSpace(exe))
            {
                continue;
            }

            var exePath = Path.Combine(dir, exe.Replace('/', '\\'));
            if (!File.Exists(exePath))
            {
                continue;
            }

            var game = new EpicGame
            {
                Title = Path.GetFileName(dir.TrimEnd('\\', '/')),
                NamespaceId = GetString(root, "namespace"),
                ItemId = GetString(root, "itemId"),
                AppName = GetString(root, "artifactId"),
                Installed = true
            };
            result[$"{game.NamespaceId}:{game.ItemId}:{game.AppName}"] = game;
        }

        return result;
    }

    private static bool IsLibraryGame(EpicGame game, Dictionary<string, CatalogItem> catalog)
    {
        catalog.TryGetValue(game.ItemId, out var catalogItem);
        var cats = catalogItem?.Categories ?? [];
        if (cats.Contains("addons") || cats.Contains("digitalextras") || cats.Contains("engines"))
        {
            return false;
        }

        if (catalogItem?.HasMainGame == true)
        {
            return false;
        }

        return !Regex.IsMatch(game.Title, @"(\bDLC\b|soundtrack|art\s*book|wallpaper|pre-game editor|resource archiver|expansion pack)", RegexOptions.IgnoreCase);
    }

    private static void AssignImage(EpicGame game, List<CatalogImage> images, bool portrait, params string[] types)
    {
        foreach (var type in types)
        {
            var image = images.FirstOrDefault(item => item.Type == type && !string.IsNullOrWhiteSpace(item.Url));
            if (image == null)
            {
                continue;
            }

            if (portrait)
            {
                game.PortraitUrl = image.Url;
                game.PortraitMd5 = image.Md5;
            }
            else
            {
                game.LandscapeUrl = image.Url;
                game.LandscapeMd5 = image.Md5;
            }

            return;
        }
    }

    private static bool IsLogo(string type) =>
        type is "DieselGameBoxLogo" or "ProductLogo";

    private static string Slugify(string title)
    {
        var cleaned = Regex.Replace(title.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        return cleaned;
    }

    private static string GetString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private sealed class CatalogItem
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public bool HasMainGame { get; set; }
        public List<string> Categories { get; } = [];
        public List<CatalogImage> Images { get; } = [];
    }

    private sealed class CatalogImage
    {
        public string Type { get; set; } = "";
        public string Url { get; set; } = "";
        public string Md5 { get; set; } = "";
    }

    private sealed class ArtEntry
    {
        public string? PortraitUrl { get; set; }
        public string? LandscapeUrl { get; set; }
        public string? LogoUrl { get; set; }
    }
}
