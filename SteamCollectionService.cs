using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Epic2Steam;

internal static class SteamCollectionService
{
    public const string CollectionName = "EPIC";

    public static void PutGamesInEpicCollection(
        string steamDir,
        string userId,
        IReadOnlyList<uint> appIds,
        Action<string>? log = null)
    {
        var cloudDir = Path.Combine(steamDir, "userdata", userId, "config", "cloudstorage");
        Directory.CreateDirectory(cloudDir);

        var namespaceFile = Path.Combine(cloudDir, "cloud-storage-namespace-1.json");
        var modifiedFile = Path.Combine(cloudDir, "cloud-storage-namespace-1.modified.json");
        var versionsFile = Path.Combine(cloudDir, "cloud-storage-namespaces.json");

        var entries = LoadEntries(namespaceFile);
        var maxVersion = 0;
        JsonArray? existingPair = null;
        string? existingKey = null;

        foreach (var node in entries)
        {
            if (node is not JsonArray pair || pair.Count < 2)
            {
                continue;
            }

            var key = pair[0]?.GetValue<string>() ?? "";
            var entry = pair[1] as JsonObject;
            if (entry == null)
            {
                continue;
            }

            if (int.TryParse(entry["version"]?.GetValue<string>(), out var version) && version > maxVersion)
            {
                maxVersion = version;
            }

            if (!key.StartsWith("user-collections.", StringComparison.Ordinal) || IsDeleted(entry))
            {
                continue;
            }

            var valueText = entry["value"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(valueText))
            {
                continue;
            }

            var value = JsonNode.Parse(valueText) as JsonObject;
            var name = value?["name"]?.GetValue<string>() ?? "";
            if (name.Equals("epic", StringComparison.OrdinalIgnoreCase))
            {
                existingPair = pair;
                existingKey = key;
            }
        }

        var collectionId = existingKey?.Substring("user-collections.".Length)
                           ?? "uc-epic" + Guid.NewGuid().ToString("N")[..10];
        var collectionKey = "user-collections." + collectionId;
        var newVersion = maxVersion + 1;
        var added = new JsonArray();
        foreach (var appId in appIds.Distinct())
        {
            added.Add(appId);
        }

        var collectionValue = new JsonObject
        {
            ["id"] = collectionId,
            ["name"] = CollectionName,
            ["added"] = added,
            ["removed"] = new JsonArray()
        };

        var newEntry = new JsonObject
        {
            ["key"] = collectionKey,
            ["timestamp"] = DateTimeOffset.Now.ToUnixTimeSeconds(),
            ["value"] = collectionValue.ToJsonString(),
            ["version"] = newVersion.ToString(),
            ["conflictResolutionMethod"] = "custom",
            ["strMethodId"] = "union-collections"
        };

        if (existingPair != null)
        {
            existingPair[1] = newEntry;
            existingPair[0] = collectionKey;
            if (existingKey != null && existingKey != collectionKey)
            {
                // keep the original key if we reused an existing collection id
            }
        }
        else
        {
            entries.Add(new JsonArray(collectionKey, newEntry));
        }

        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(namespaceFile, entries.ToJsonString(), utf8);
        File.WriteAllText(modifiedFile, $"[\"{collectionKey}\"]", utf8);
        WriteNamespaceVersion(versionsFile, newVersion, utf8);
        log?.Invoke($"已将 {appIds.Count} 个游戏放入 Steam 分类 {CollectionName}");
    }

    private static JsonArray LoadEntries(string namespaceFile)
    {
        if (!File.Exists(namespaceFile))
        {
            return [];
        }

        return JsonNode.Parse(File.ReadAllText(namespaceFile)) as JsonArray ?? [];
    }

    private static bool IsDeleted(JsonObject entry)
    {
        return entry["is_deleted"]?.GetValue<bool>() == true;
    }

    private static void WriteNamespaceVersion(string versionsFile, int version, Encoding encoding)
    {
        JsonArray versions;
        if (File.Exists(versionsFile))
        {
            versions = JsonNode.Parse(File.ReadAllText(versionsFile)) as JsonArray ?? [];
        }
        else
        {
            versions = [];
        }

        var updated = false;
        foreach (var node in versions)
        {
            if (node is JsonArray pair && pair.Count >= 2 && pair[0]?.GetValue<int>() == 1)
            {
                pair[1] = version.ToString();
                updated = true;
                break;
            }
        }

        if (!updated)
        {
            versions.Insert(0, new JsonArray(1, version.ToString()));
        }

        File.WriteAllText(versionsFile, versions.ToJsonString(), encoding);
    }
}
