using System.Text;
using System.Text.Json;

namespace Epic2Steam;

/// <summary>
/// 根据 Epic 本地安装记录，生成 Steam 快捷方式的安装标记。
/// </summary>
internal static class EpicInstallMarker
{
    public static List<EpicShortcutMark> BuildMarks(AppConfig config)
    {
        var installedByUri = EpicLibrary.LoadGames(config)
            .GroupBy(game => game.LaunchUri, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Any(game => game.Installed), StringComparer.OrdinalIgnoreCase);
        var marks = new List<EpicShortcutMark>();
        var userIds = string.IsNullOrWhiteSpace(config.SteamUserId)
            ? PathDetector.FindSteamUserIds(config.SteamDir)
            : [config.SteamUserId];

        foreach (var userId in userIds)
        {
            var shortcutsPath = Path.Combine(config.SteamDir, "userdata", userId, "config", "shortcuts.vdf");
            foreach (var shortcut in SteamShortcuts.Read(shortcutsPath))
            {
                if (!installedByUri.TryGetValue(shortcut.LaunchOptions, out var installed)
                    && !TryMatchLaunchUri(shortcut.LaunchOptions, installedByUri, out installed))
                {
                    continue;
                }

                marks.Add(new EpicShortcutMark
                {
                    AppId = shortcut.AppId,
                    Title = shortcut.AppName,
                    Installed = installed
                });
            }
        }

        return marks
            .GroupBy(mark => mark.AppId)
            .Select(group => group.First())
            .ToList();
    }

    public static async Task<MarkResult?> ApplyAsync(IReadOnlyList<EpicShortcutMark> marks, CancellationToken cancellationToken)
    {
        if (marks.Count == 0)
        {
            return new MarkResult();
        }

        var payload = JsonSerializer.Serialize(marks.Select(mark => new
        {
            appId = mark.AppId,
            installed = mark.Installed
        }));
        var expression = BuildScript(payload);
        var value = await SteamCdpClient.EvaluateAsync(expression, cancellationToken);
        if (value == null)
        {
            return null;
        }

        return new MarkResult
        {
            Changed = value.Value.TryGetProperty("changed", out var changed) ? changed.GetInt32() : 0,
            MarkedInstalled = value.Value.TryGetProperty("markedInstalled", out var installed) ? installed.GetInt32() : 0,
            MarkedUninstalled = value.Value.TryGetProperty("markedUninstalled", out var uninstalled) ? uninstalled.GetInt32() : 0,
            Missing = value.Value.TryGetProperty("missing", out var missing) ? missing.GetInt32() : 0
        };
    }

    private static string BuildScript(string payload)
    {
        var builder = new StringBuilder();
        builder.Append("(() => {");
        builder.Append("const marks = ").Append(payload).Append(';');
        builder.Append("""
            let changed = 0, markedInstalled = 0, markedUninstalled = 0, missing = 0;
            const touched = [];
            for (const mark of marks) {
              const app = appStore.GetAppOverviewByAppID(mark.appId) || appStore.allApps.find(item => item.appid === mark.appId);
              if (!app || !app.BIsShortcut || !app.BIsShortcut()) { missing++; continue; }
              const local = app.local_per_client_data || (app.per_client_data && app.per_client_data[0]);
              if (!local) { missing++; continue; }
              if (mark.installed) markedInstalled++; else markedUninstalled++;
              if (local.installed !== mark.installed) {
                local.installed = mark.installed;
                if (app.per_client_data) {
                  for (const entry of app.per_client_data) {
                    if (!entry.clientid || entry.clientid === "0" || entry.clientid === 0) entry.installed = mark.installed;
                  }
                }
                changed++;
                touched.push(app);
              }
            }
            if (changed > 0 && typeof collectionStore !== "undefined" && collectionStore.OnAppOverviewChange) {
              try { collectionStore.OnAppOverviewChange(touched); } catch (e) {}
            }
            return { changed, markedInstalled, markedUninstalled, missing };
            """);
        builder.Append("})()");
        return builder.ToString();
    }

    private static bool TryMatchLaunchUri(string launchOptions, Dictionary<string, bool> installedByUri, out bool installed)
    {
        installed = false;
        if (string.IsNullOrWhiteSpace(launchOptions))
        {
            return false;
        }

        foreach (var pair in installedByUri)
        {
            if (launchOptions.Contains(pair.Key, StringComparison.OrdinalIgnoreCase)
                || pair.Key.Contains(launchOptions, StringComparison.OrdinalIgnoreCase))
            {
                installed = pair.Value;
                return true;
            }
        }

        return false;
    }
}

internal sealed class EpicShortcutMark
{
    public uint AppId { get; set; }
    public string Title { get; set; } = "";
    public bool Installed { get; set; }
}

internal sealed class MarkResult
{
    public int Changed { get; set; }
    public int MarkedInstalled { get; set; }
    public int MarkedUninstalled { get; set; }
    public int Missing { get; set; }
}
