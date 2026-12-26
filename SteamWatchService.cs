using System.Diagnostics;

namespace Epic2Steam;

/// <summary>
/// Steam 启动后，持续把未下载的 Epic 快捷方式标成未安装。
/// </summary>
internal static class SteamWatchService
{
    private const string MutexName = "Epic2SteamWatch";

    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Epic2Steam",
        "watch.log");

    public static string StatusPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Epic2Steam",
        "watch-status.txt");

    private static string StopPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Epic2Steam",
        "watch.stop");

    public static int Run()
    {
        using var mutex = new Mutex(true, MutexName, out var created);
        if (!created)
        {
            return 0;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        ClearStop();
        RegisterStartup();
        Log("监视已启动。Steam 打开后会把未下载的 Epic 游戏标成未安装。");
        WriteStatus("监视已启动，等待 Steam。");

        var lastSummary = "";
        while (true)
        {
            try
            {
                if (File.Exists(StopPath))
                {
                    Log("监视已停止。");
                    WriteStatus("标记已关闭。");
                    return 0;
                }

                var config = AppConfig.LoadOrDetect();
                if (!config.MarkUninstalledDim)
                {
                    Log("标记已关闭。");
                    WriteStatus("标记已关闭。");
                    return 0;
                }

                EnsureDebugPort(config.SteamDir);
                if (!SteamCdpClient.IsAvailableAsync(CancellationToken.None).GetAwaiter().GetResult())
                {
                    WriteStatus("等待 Steam 打开。");
                    Thread.Sleep(3000);
                    continue;
                }

                var marks = EpicInstallMarker.BuildMarks(config);
                var result = EpicInstallMarker.ApplyAsync(marks, CancellationToken.None).GetAwaiter().GetResult();
                if (result != null)
                {
                    var summary = $"已安装 {result.MarkedInstalled}，未安装 {result.MarkedUninstalled}，本次成功 {result.Changed}，未匹配 {result.Missing}";
                    WriteStatus(summary);
                    if (summary != lastSummary || result.Changed > 0)
                    {
                        Log(summary);
                        lastSummary = summary;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("监视出错: " + ex.Message);
            }

            Thread.Sleep(4000);
        }
    }

    public static void ApplyEnabled(bool enabled)
    {
        if (enabled)
        {
            ClearStop();
            EnsureRunning();
            return;
        }

        RequestStop();
        RemoveStartup();
        StopWatchProcess();
        WriteStatus("标记已关闭。");
    }

    public static string ReadStatus()
    {
        try
        {
            return File.Exists(StatusPath) ? File.ReadAllText(StatusPath).Trim() : "";
        }
        catch
        {
            return "";
        }
    }

    public static void EnsureRunning()
    {
        var config = AppConfig.LoadOrDetect();
        if (!config.MarkUninstalledDim)
        {
            return;
        }

        ClearStop();
        RegisterStartup();
        if (IsWatchRunning())
        {
            return;
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            Arguments = "--watch",
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    public static void EnsureDebugPort(string steamDir)
    {
        if (string.IsNullOrWhiteSpace(steamDir) || !Directory.Exists(steamDir))
        {
            return;
        }

        var flag = Path.Combine(steamDir, ".cef-enable-remote-debugging");
        if (!File.Exists(flag))
        {
            File.WriteAllText(flag, "");
            Log("已打开 Steam 本机调试接口。需要重新启动 Steam 后才会生效。");
        }
    }

    private static bool IsWatchRunning()
    {
        try
        {
            using var mutex = Mutex.OpenExisting(MutexName);
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
    }

    private static void RequestStop()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StopPath)!);
        File.WriteAllText(StopPath, "stop");
    }

    private static void ClearStop()
    {
        if (File.Exists(StopPath))
        {
            File.Delete(StopPath);
        }
    }

    private static void StopWatchProcess()
    {
        foreach (var process in Process.GetProcessesByName("Epic2Steam"))
        {
            try
            {
                var commandLine = GetCommandLine(process.Id);
                if (commandLine.Contains("--watch", StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // 进程可能已经退出。
            }
        }
    }

    private static string GetCommandLine(int processId)
    {
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                $"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {processId}");
            foreach (var item in searcher.Get())
            {
                return item["CommandLine"]?.ToString() ?? "";
            }
        }
        catch
        {
            return "";
        }

        return "";
    }

    private static void RemoveStartup()
    {
        var commandPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            "Epic2SteamWatch.cmd");
        if (File.Exists(commandPath))
        {
            File.Delete(commandPath);
        }
    }

    private static void WriteStatus(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StatusPath)!);
            File.WriteAllText(StatusPath, message);
        }
        catch
        {
            // 状态写失败不影响标记。
        }
    }

    private static void RegisterStartup()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            return;
        }

        var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var commandPath = Path.Combine(startup, "Epic2SteamWatch.cmd");
        var content = "@echo off" + Environment.NewLine
                      + "start \"\" \"" + exe + "\" --watch" + Environment.NewLine;
        if (!File.Exists(commandPath) || File.ReadAllText(commandPath) != content)
        {
            File.WriteAllText(commandPath, content);
        }
    }

    private static void Log(string message)
    {
        var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + Environment.NewLine;
        File.AppendAllText(LogPath, line);
    }
}
