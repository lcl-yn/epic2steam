using System.Text;

namespace Epic2Steam;

internal sealed class SteamShortcut
{
    public uint AppId { get; set; }
    public string AppName { get; set; } = "";
    public string Exe { get; set; } = "";
    public string StartDir { get; set; } = "";
    public string Icon { get; set; } = "";
    public string ShortcutPath { get; set; } = "";
    public string LaunchOptions { get; set; } = "";
    public int IsHidden { get; set; }
    public int AllowDesktopConfig { get; set; } = 1;
    public int AllowOverlay { get; set; } = 1;
    public int OpenVr { get; set; }
    public int Devkit { get; set; }
    public string DevkitGameId { get; set; } = "";
    public int DevkitOverrideAppId { get; set; }
    public int LastPlayTime { get; set; }
    public List<string> Tags { get; set; } = [];

    public bool IsManagedEpicShortcut =>
        Tags.Contains("Epic2Steam")
        || Tags.Contains("EGS")
        || DevkitGameId.StartsWith("boilr", StringComparison.OrdinalIgnoreCase)
           && LaunchOptions.Contains("com.epicgames.launcher", StringComparison.OrdinalIgnoreCase)
        || LaunchOptions.Contains("com.epicgames.launcher://apps/", StringComparison.OrdinalIgnoreCase);
}

internal static class SteamShortcuts
{
    public const string ToolTag = "Epic2Steam";

    public static uint CalculateAppId(string exe, string appName)
    {
        var bytes = Encoding.UTF8.GetBytes(exe + appName);
        return Crc32(bytes) | 0x80000000;
    }

    public static List<SteamShortcut> Read(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            return [];
        }

        var data = File.ReadAllBytes(path);
        var reader = new VdfReader(data);
        var root = reader.ReadRoot();
        if (!root.Children.TryGetValue("shortcuts", out var shortcutsNode) || shortcutsNode.Map == null)
        {
            return [];
        }

        var result = new List<SteamShortcut>();
        foreach (var entry in shortcutsNode.Map.OrderBy(kv => int.TryParse(kv.Key, out var n) ? n : int.MaxValue))
        {
            if (entry.Value.Map == null)
            {
                continue;
            }

            result.Add(FromMap(entry.Value.Map));
        }

        return result;
    }

    public static void Write(string path, List<SteamShortcut> shortcuts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var writer = new VdfWriter();
        writer.Write(shortcuts);
        File.WriteAllBytes(path, writer.ToArray());
    }

    public static SteamShortcut CreateEpicShortcut(EpicGame game, string epicLauncher)
    {
        // 已下载的游戏指向 Epic 启动器。未下载游戏的亮暗由 Steam 启动后的安装标记决定。
        // 未下载的游戏仍指向占位路径，避免误启动到启动器本身。
        var exe = game.Installed ? epicLauncher : GetNotInstalledExePath(game);
        var startDir = game.Installed
            ? Path.GetDirectoryName(epicLauncher) ?? ""
            : Path.GetDirectoryName(exe) ?? "";
        var shortcut = new SteamShortcut
        {
            AppName = game.Title,
            Exe = exe,
            StartDir = startDir,
            Icon = File.Exists(epicLauncher) ? epicLauncher : exe,
            LaunchOptions = game.LaunchUri,
            DevkitGameId = ToolTag,
            Tags = [ToolTag, "EGS", game.Installed ? "Installed" : "Not Installed"]
        };
        shortcut.AppId = CalculateAppId(shortcut.Exe, shortcut.AppName);
        return shortcut;
    }

    public static string GetNotInstalledExePath(EpicGame game)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Epic2Steam",
            "not-installed",
            SanitizePathPart(game.AppName));
        return Path.Combine(folder, "not-installed.exe");
    }

    private static string SanitizePathPart(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray();
        var cleaned = new string(chars).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "unknown" : cleaned;
    }

    private static SteamShortcut FromMap(Dictionary<string, VdfNode> map)
    {
        var shortcut = new SteamShortcut
        {
            AppId = unchecked((uint)GetInt(map, "appid")),
            AppName = GetString(map, "AppName", "appname"),
            Exe = GetString(map, "Exe", "exe"),
            StartDir = GetString(map, "StartDir", "startdir"),
            Icon = GetString(map, "icon"),
            ShortcutPath = GetString(map, "ShortcutPath"),
            LaunchOptions = GetString(map, "LaunchOptions"),
            IsHidden = GetInt(map, "IsHidden"),
            AllowDesktopConfig = GetInt(map, "AllowDesktopConfig", 1),
            AllowOverlay = GetInt(map, "AllowOverlay", 1),
            OpenVr = GetInt(map, "OpenVR", GetInt(map, "openvr")),
            Devkit = GetInt(map, "Devkit"),
            DevkitGameId = GetString(map, "DevkitGameID"),
            DevkitOverrideAppId = GetInt(map, "DevkitOverrideAppID"),
            LastPlayTime = GetInt(map, "LastPlayTime")
        };

        if (map.TryGetValue("tags", out var tags) && tags.Map != null)
        {
            shortcut.Tags = tags.Map
                .OrderBy(kv => int.TryParse(kv.Key, out var n) ? n : int.MaxValue)
                .Select(kv => kv.Value.StringValue ?? "")
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .ToList();
        }

        return shortcut;
    }

    private static string GetString(Dictionary<string, VdfNode> map, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (map.TryGetValue(key, out var node) && node.StringValue != null)
            {
                return node.StringValue;
            }
        }

        return "";
    }

    private static int GetInt(Dictionary<string, VdfNode> map, string key, int fallback = 0)
    {
        return map.TryGetValue(key, out var node) && node.IntValue.HasValue ? node.IntValue.Value : fallback;
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    private sealed class VdfNode
    {
        public string? StringValue { get; set; }
        public int? IntValue { get; set; }
        public Dictionary<string, VdfNode>? Map { get; set; }
        public Dictionary<string, VdfNode> Children => Map ?? [];
    }

    private sealed class VdfReader
    {
        private readonly byte[] _data;
        private int _pos;

        public VdfReader(byte[] data)
        {
            _data = data;
        }

        public VdfNode ReadRoot()
        {
            var root = new VdfNode { Map = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase) };
            while (_pos < _data.Length)
            {
                var type = _data[_pos++];
                if (type == 0x08)
                {
                    break;
                }

                var key = ReadString();
                root.Map[key] = ReadValue(type);
            }

            return root;
        }

        private VdfNode ReadValue(byte type)
        {
            return type switch
            {
                0x00 => ReadMap(),
                0x01 => new VdfNode { StringValue = ReadString() },
                0x02 => new VdfNode { IntValue = ReadInt32() },
                _ => throw new InvalidDataException($"不支持的 shortcuts.vdf 类型: {type}")
            };
        }

        private VdfNode ReadMap()
        {
            var map = new Dictionary<string, VdfNode>(StringComparer.OrdinalIgnoreCase);
            while (_pos < _data.Length)
            {
                var type = _data[_pos++];
                if (type == 0x08)
                {
                    break;
                }

                var key = ReadString();
                map[key] = ReadValue(type);
            }

            return new VdfNode { Map = map };
        }

        private string ReadString()
        {
            var start = _pos;
            while (_pos < _data.Length && _data[_pos] != 0)
            {
                _pos++;
            }

            var value = Encoding.UTF8.GetString(_data, start, _pos - start);
            if (_pos < _data.Length)
            {
                _pos++;
            }

            return value;
        }

        private int ReadInt32()
        {
            var value = BitConverter.ToInt32(_data, _pos);
            _pos += 4;
            return value;
        }
    }

    private sealed class VdfWriter
    {
        private readonly MemoryStream _stream = new();

        public void Write(List<SteamShortcut> shortcuts)
        {
            WriteMapStart("shortcuts");
            for (var i = 0; i < shortcuts.Count; i++)
            {
                WriteShortcut(i.ToString(), shortcuts[i]);
            }

            WriteMapEnd();
            WriteMapEnd();
        }

        public byte[] ToArray() => _stream.ToArray();

        private void WriteShortcut(string index, SteamShortcut shortcut)
        {
            WriteMapStart(index);
            WriteInt("appid", unchecked((int)shortcut.AppId));
            WriteString("AppName", shortcut.AppName);
            WriteString("Exe", shortcut.Exe);
            WriteString("StartDir", shortcut.StartDir);
            WriteString("icon", shortcut.Icon);
            WriteString("ShortcutPath", shortcut.ShortcutPath);
            WriteString("LaunchOptions", shortcut.LaunchOptions);
            WriteInt("IsHidden", shortcut.IsHidden);
            WriteInt("AllowDesktopConfig", shortcut.AllowDesktopConfig);
            WriteInt("AllowOverlay", shortcut.AllowOverlay);
            WriteInt("OpenVR", shortcut.OpenVr);
            WriteInt("Devkit", shortcut.Devkit);
            WriteString("DevkitGameID", shortcut.DevkitGameId);
            WriteInt("DevkitOverrideAppID", shortcut.DevkitOverrideAppId);
            WriteInt("LastPlayTime", shortcut.LastPlayTime);
            WriteMapStart("tags");
            for (var i = 0; i < shortcut.Tags.Count; i++)
            {
                WriteString(i.ToString(), shortcut.Tags[i]);
            }

            WriteMapEnd();
            WriteMapEnd();
        }

        private void WriteMapStart(string key)
        {
            _stream.WriteByte(0x00);
            WriteRawString(key);
        }

        private void WriteMapEnd()
        {
            _stream.WriteByte(0x08);
        }

        private void WriteString(string key, string value)
        {
            _stream.WriteByte(0x01);
            WriteRawString(key);
            WriteRawString(value ?? "");
        }

        private void WriteInt(string key, int value)
        {
            _stream.WriteByte(0x02);
            WriteRawString(key);
            _stream.Write(BitConverter.GetBytes(value));
        }

        private void WriteRawString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            _stream.Write(bytes);
            _stream.WriteByte(0x00);
        }
    }
}
