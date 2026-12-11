using System.Text.Json;
using SerialLink.Core.Models;

namespace SerialLink.Core.Storage;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static SavedSettings? Load(string path)
    {
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(path))
            ?? throw new FormatException("配置为空");
    }

    public static void Save(string path, SavedSettings settings)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, WriteOptions));
        File.Move(tempPath, path, overwrite: true);
    }

    public static CommandItem[] LoadCommands(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<CommandItem[]>(json)
            ?? throw new FormatException("指令文件为空");
    }

    public static void SaveCommands(string path, IEnumerable<CommandItem> commands)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(commands.ToArray(), WriteOptions));
        File.Move(tempPath, path, overwrite: true);
    }
}
