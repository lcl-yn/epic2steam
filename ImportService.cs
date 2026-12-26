using System.Diagnostics;

namespace Epic2Steam;

internal sealed class ImportResult
{
    public int GameCount { get; set; }
    public int InstalledCount { get; set; }
    public int ArtworkCount { get; set; }
    public int SuccessCount { get; set; }
    public int FailedCount { get; set; }
    public int SkippedCount { get; set; }
    public string SteamUserId { get; set; } = "";
}

internal sealed class ImportProgress
{
    public int Current { get; set; }
    public int Total { get; set; }
    public string Message { get; set; } = "";
}

internal static class ImportService
{
    public static int RunHeadless()
    {
        try
        {
            var config = AppConfig.LoadOrDetect();
            var result = RunAsync(config, Console.WriteLine, CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine($"导入完成: {result.GameCount} 个游戏, 封面 {result.ArtworkCount}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    public static async Task<ImportResult> RunAsync(
        AppConfig config,
        Action<string> log,
        CancellationToken cancellationToken,
        Action<ImportProgress>? progress = null)
    {
        Validate(config);
        config.Save();

        Report(progress, 0, 1, "正在读取 Epic 游戏库...");
        log("正在读取 Epic 游戏库...");
        var games = EpicLibrary.LoadGames(config, log);
        if (games.Count == 0)
        {
            throw new InvalidOperationException("没有可导入的 Epic 游戏。");
        }

        var skipped = CountSkipped(config, games.Count);

        if (config.PreferChineseTitles)
        {
            log("正在获取 Epic 中文标题...");
            await ChineseTitleService.ApplyAsync(config, games, log, cancellationToken);
            UniquifyTitles(games);
        }

        var userIds = ResolveUserIds(config);
        if (userIds.Count == 0)
        {
            throw new InvalidOperationException("找不到 Steam 用户目录，请确认 Steam 路径和登录账号。");
        }

        var steamWasRunning = IsSteamRunning();
        if (steamWasRunning)
        {
            log("正在关闭 Steam...");
            StopSteam(config.SteamDir);
        }

        var imported = new List<(EpicGame Game, uint AppId)>();
        var failed = 0;
        var success = 0;
        foreach (var userId in userIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shortcutsPath = Path.Combine(config.SteamDir, "userdata", userId, "config", "shortcuts.vdf");
            BackupShortcuts(shortcutsPath, userId);

            var existing = SteamShortcuts.Read(shortcutsPath)
                .Where(s => !s.IsManagedEpicShortcut)
                .ToList();

            imported.Clear();
            var written = 0;
            foreach (var game in games)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var shortcut = SteamShortcuts.CreateEpicShortcut(game, config.EpicLauncher);
                    existing.RemoveAll(s => s.AppId == shortcut.AppId);
                    existing.Add(shortcut);
                    imported.Add((game, shortcut.AppId));
                    written++;
                }
                catch (Exception ex)
                {
                    failed++;
                    log("失败: " + game.Title + "，" + ex.Message);
                }

                Report(progress, written + failed, games.Count, $"正在写入快捷方式 {written + failed}/{games.Count}");
            }

            SteamShortcuts.Write(shortcutsPath, existing);
            success = imported.Count;
            log($"已写入 Steam 用户 {userId} 的快捷方式: {success} 个");

            if (config.CreateEpicCollection)
            {
                SteamCollectionService.PutGamesInEpicCollection(
                    config.SteamDir,
                    userId,
                    imported.Select(item => item.AppId).ToList(),
                    log);
            }
        }

        var artworkCount = 0;
        if (config.DownloadArtwork)
        {
            log("正在写入 Epic 封面...");
            artworkCount = await ArtworkService.ApplyArtworkAsync(
                config,
                imported,
                log,
                cancellationToken,
                (current, total) => Report(progress, current, total, $"正在写入封面 {current}/{total}"));
        }

        if (config.MarkUninstalledDim)
        {
            SteamWatchService.EnsureDebugPort(config.SteamDir);
            SteamWatchService.ApplyEnabled(true);
        }
        else
        {
            SteamWatchService.ApplyEnabled(false);
        }

        if (config.RestartSteam || steamWasRunning)
        {
            log("正在启动 Steam...");
            StartSteam(config.SteamDir);
            if (config.MarkUninstalledDim)
            {
                log("Steam 启动后，会自动把未下载的 Epic 游戏标成未安装。");
            }
        }

        Report(progress, games.Count, games.Count, "导入完成");
        return new ImportResult
        {
            GameCount = games.Count,
            InstalledCount = games.Count(g => g.Installed),
            ArtworkCount = artworkCount,
            SuccessCount = success,
            FailedCount = failed,
            SkippedCount = skipped,
            SteamUserId = string.Join(",", userIds)
        };
    }

    private static int CountSkipped(AppConfig config, int importedCount)
    {
        if (config.IncludeUninstalled)
        {
            return 0;
        }

        var allConfig = new AppConfig
        {
            SteamDir = config.SteamDir,
            EpicLauncher = config.EpicLauncher,
            EpicDataDir = config.EpicDataDir,
            SteamUserId = config.SteamUserId,
            IncludeUninstalled = true
        };
        var allCount = EpicLibrary.LoadGames(allConfig).Count;
        return Math.Max(0, allCount - importedCount);
    }

    private static void Report(Action<ImportProgress>? progress, int current, int total, string message)
    {
        progress?.Invoke(new ImportProgress
        {
            Current = current,
            Total = Math.Max(total, 1),
            Message = message
        });
    }

    private static void UniquifyTitles(List<EpicGame> games)
    {
        var counts = games
            .GroupBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        foreach (var game in games)
        {
            if (counts[game.Title] <= 1)
            {
                continue;
            }

            var shortId = game.AppName.Length > 8 ? game.AppName[..8] : game.AppName;
            game.Title = $"{game.Title} [{shortId}]";
        }
    }

    private static void Validate(AppConfig config)
    {
        if (!PathDetector.IsSteamDir(config.SteamDir))
        {
            throw new InvalidOperationException("Steam 目录无效，请选择包含 steam.exe 的文件夹。");
        }

        if (!File.Exists(config.EpicLauncher))
        {
            throw new InvalidOperationException("Epic 启动器路径无效。");
        }

        if (!Directory.Exists(config.EpicDataDir))
        {
            throw new InvalidOperationException("Epic 数据目录无效。");
        }
    }

    private static List<string> ResolveUserIds(AppConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.SteamUserId))
        {
            return [config.SteamUserId];
        }

        return PathDetector.FindSteamUserIds(config.SteamDir);
    }

    private static void BackupShortcuts(string shortcutsPath, string userId)
    {
        if (!File.Exists(shortcutsPath))
        {
            return;
        }

        var backupDir = Path.Combine(AppContext.BaseDirectory, "backup");
        Directory.CreateDirectory(backupDir);
        var backupPath = Path.Combine(backupDir, $"{userId}-{DateTime.Now:yyyyMMdd-HHmmss}-shortcuts.vdf");
        File.Copy(shortcutsPath, backupPath, overwrite: true);
    }

    private static bool IsSteamRunning()
    {
        return Process.GetProcessesByName("steam").Length > 0;
    }

    private static void StopSteam(string steamDir)
    {
        var steamExe = Path.Combine(steamDir, "steam.exe");
        Process.Start(new ProcessStartInfo
        {
            FileName = steamExe,
            Arguments = "-shutdown",
            UseShellExecute = false
        });

        var deadline = DateTime.Now.AddSeconds(40);
        while (DateTime.Now < deadline)
        {
            if (!IsSteamRunning())
            {
                Thread.Sleep(1000);
                return;
            }

            Thread.Sleep(500);
        }

        foreach (var process in Process.GetProcessesByName("steam"))
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
        }

        Thread.Sleep(1000);
    }

    private static void StartSteam(string steamDir)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(steamDir, "steam.exe"),
            UseShellExecute = true
        });
    }
}
