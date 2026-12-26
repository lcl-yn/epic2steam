namespace Epic2Steam;

internal static class ArtworkService
{
    private static readonly HttpClient Http = CreateClient();

    public static async Task<int> ApplyArtworkAsync(
        AppConfig config,
        IReadOnlyList<(EpicGame Game, uint AppId)> items,
        Action<string>? log,
        CancellationToken cancellationToken,
        Action<int, int>? progress = null)
    {
        var userIds = ResolveUserIds(config);
        var saved = 0;

        foreach (var userId in userIds)
        {
            var gridDir = Path.Combine(config.SteamDir, "userdata", userId, "config", "grid");
            Directory.CreateDirectory(gridDir);

            var index = 0;
            foreach (var item in items)
            {
                index++;
                progress?.Invoke(index, items.Count);
                cancellationToken.ThrowIfCancellationRequested();
                var wrote = 0;
                wrote += await SaveImageAsync(config, item.Game.PortraitUrl, item.Game.PortraitMd5, Path.Combine(gridDir, $"{item.AppId}p.jpg"), cancellationToken) ? 1 : 0;
                wrote += await SaveImageAsync(config, item.Game.LandscapeUrl, item.Game.LandscapeMd5, Path.Combine(gridDir, $"{item.AppId}.jpg"), cancellationToken) ? 1 : 0;
                wrote += await SaveImageAsync(config, item.Game.LandscapeUrl, item.Game.LandscapeMd5, Path.Combine(gridDir, $"{item.AppId}_hero.jpg"), cancellationToken) ? 1 : 0;
                if (!string.IsNullOrWhiteSpace(item.Game.LogoUrl))
                {
                    var logoExt = item.Game.LogoUrl.Contains(".png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpg";
                    wrote += await SaveImageAsync(config, item.Game.LogoUrl, null, Path.Combine(gridDir, $"{item.AppId}_logo.{logoExt}"), cancellationToken) ? 1 : 0;
                }

                if (wrote > 0)
                {
                    saved++;
                }
            }
        }

        log?.Invoke($"已写入封面的游戏: {saved}/{items.Count}");
        return saved;
    }

    private static async Task<bool> SaveImageAsync(
        AppConfig config,
        string? url,
        string? md5,
        string destPath,
        CancellationToken cancellationToken)
    {
        if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
        {
            return true;
        }

        var local = FindLocalImage(config.EpicDataDir, md5);
        if (local != null)
        {
            File.Copy(local, destPath, overwrite: true);
            return true;
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            using var response = await Http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (bytes.Length == 0)
            {
                return false;
            }

            await File.WriteAllBytesAsync(destPath, bytes, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? FindLocalImage(string epicDataDir, string? md5)
    {
        if (string.IsNullOrWhiteSpace(md5))
        {
            return null;
        }

        var images = Path.Combine(epicDataDir, "images");
        foreach (var ext in new[] { ".jpg", ".png", ".webp" })
        {
            var path = Path.Combine(images, md5 + ext);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static List<string> ResolveUserIds(AppConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.SteamUserId))
        {
            return [config.SteamUserId];
        }

        return PathDetector.FindSteamUserIds(config.SteamDir);
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Epic2Steam/1.0");
        return client;
    }
}
