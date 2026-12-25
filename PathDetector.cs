using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Epic2Steam;

internal static class PathDetector
{
    public static string? FindSteamDir()
    {
        var fromRegistry = ReadRegistryString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        if (IsSteamDir(fromRegistry))
        {
            return NormalizeDir(fromRegistry!);
        }

        foreach (var candidate in new[]
                 {
                     @"C:\Program Files (x86)\Steam",
                     @"C:\Program Files\Steam",
                     @"D:\E\steam",
                     @"D:\Steam"
                 })
        {
            if (IsSteamDir(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string? FindEpicLauncher()
    {
        var protocol = ReadRegistryString(Registry.CurrentUser, @"SOFTWARE\Classes\com.epicgames.launcher\shell\open\command", null)
                       ?? ReadRegistryString(Registry.LocalMachine, @"SOFTWARE\Classes\com.epicgames.launcher\shell\open\command", null);
        var fromProtocol = ExtractExePath(protocol);
        if (File.Exists(fromProtocol))
        {
            return fromProtocol;
        }

        foreach (var candidate in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Epic Games\Launcher\EpicGamesLauncher.exe"),
                     @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
                     @"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"
                 })
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string? FindEpicDataDir()
    {
        var appDataPath = ReadRegistryString(Registry.CurrentUser, @"Software\Epic Games\EpicGamesLauncher", "AppDataPath");
        if (!string.IsNullOrWhiteSpace(appDataPath) && Directory.Exists(appDataPath))
        {
            return NormalizeDir(appDataPath);
        }

        var eglv2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2");
        if (Directory.Exists(eglv2))
        {
            return eglv2;
        }

        var legacy = @"C:\ProgramData\Epic\EpicGamesLauncher\Data";
        return Directory.Exists(legacy) ? legacy : null;
    }

    public static List<string> FindSteamUserIds(string steamDir)
    {
        var userdata = Path.Combine(steamDir, "userdata");
        if (!Directory.Exists(userdata))
        {
            return [];
        }

        return Directory.GetDirectories(userdata)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name) && name.All(char.IsDigit))
            .Cast<string>()
            .OrderBy(name => name)
            .ToList();
    }

    public static string? FindPreferredSteamUserId(string steamDir)
    {
        var users = FindSteamUserIds(steamDir);
        if (users.Count == 0)
        {
            return null;
        }

        var loginUsers = Path.Combine(steamDir, @"config\loginusers.vdf");
        if (File.Exists(loginUsers))
        {
            var text = File.ReadAllText(loginUsers);
            var matches = Regex.Matches(text, "\"(?<id>7656\\d+)\"\\s*\\{(?<body>.*?)\\n\\t\\}", RegexOptions.Singleline);
            string? autoLoginUser = null;
            string? newestUser = null;
            long newestTs = -1;
            foreach (Match match in matches)
            {
                var steamId64 = match.Groups["id"].Value;
                if (!ulong.TryParse(steamId64, out var id64) || id64 < 76561197960265728UL)
                {
                    continue;
                }

                var accountId = (id64 - 76561197960265728UL).ToString();
                if (!users.Contains(accountId))
                {
                    continue;
                }

                var body = match.Groups["body"].Value;
                if (body.Contains("\"AutoLogin\"\t\t\"1\"") || body.Contains("\"AutoLogin\"\t\t\"1\""))
                {
                    autoLoginUser = accountId;
                }

                var tsMatch = Regex.Match(body, "\"timestamp\"\\s+\"(?<ts>\\d+)\"");
                if (tsMatch.Success && long.TryParse(tsMatch.Groups["ts"].Value, out var ts) && ts >= newestTs)
                {
                    newestTs = ts;
                    newestUser = accountId;
                }
            }

            if (!string.IsNullOrWhiteSpace(autoLoginUser))
            {
                return autoLoginUser;
            }

            if (!string.IsNullOrWhiteSpace(newestUser))
            {
                return newestUser;
            }
        }

        return users
            .Select(id => new
            {
                Id = id,
                Time = Directory.GetLastWriteTime(Path.Combine(steamDir, "userdata", id))
            })
            .OrderByDescending(x => x.Time)
            .First()
            .Id;
    }

    public static bool IsSteamDir(string? path)
    {
        return !string.IsNullOrWhiteSpace(path)
               && File.Exists(Path.Combine(path, "steam.exe"));
    }

    private static string NormalizeDir(string path)
    {
        return Path.GetFullPath(path.Replace('/', '\\'));
    }

    private static string? ExtractExePath(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var match = Regex.Match(command, "\"(?<path>[^\"]+\\.exe)\"", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            return match.Groups["path"].Value;
        }

        var exeIndex = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exeIndex >= 0 ? command[..(exeIndex + 4)].Trim().Trim('"') : null;
    }

    private static string? ReadRegistryString(RegistryKey root, string subKey, string? name)
    {
        try
        {
            using var key = root.OpenSubKey(subKey);
            return key?.GetValue(name ?? "") as string;
        }
        catch
        {
            return null;
        }
    }
}
