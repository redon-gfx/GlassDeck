namespace GlassDeck.Core;

/// <summary>
/// Named copies of the whole config, kept in a snapshots folder beside
/// config.json. Save one before rearranging; restore to get that layout back.
/// </summary>
public static class SnapshotStore
{
    public static string SnapshotDir(string configPath)
    {
        string full = Path.GetFullPath(
            string.IsNullOrWhiteSpace(configPath) ? ConfigStore.ResolvePath(null, false) : configPath);
        string dir = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(dir)) dir = Directory.GetCurrentDirectory();
        return Path.Combine(dir, "snapshots");
    }

    /// <summary>Make a user/agent-supplied name safe as a file name. Throws when nothing usable remains.</summary>
    public static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("snapshot name is empty");
        string trimmed = name.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        System.Text.StringBuilder sb = new System.Text.StringBuilder(trimmed.Length);
        foreach (char c in trimmed)
        {
            bool bad = c == '/' || c == '\\' || c == ':' || char.IsControl(c);
            if (!bad)
            {
                foreach (char inv in invalid)
                    if (c == inv) { bad = true; break; }
            }
            sb.Append(bad ? '-' : c);
        }
        string clean = sb.ToString().Trim();
        // Neutralize ".." so a name can never walk out of the snapshots folder.
        while (clean.Contains("..")) clean = clean.Replace("..", "-");
        clean = clean.Trim().Trim('.').Trim();
        // Collapse runs of '-' produced by replaced separators.
        while (clean.Contains("--")) clean = clean.Replace("--", "-");
        clean = clean.Trim('-', ' ');
        if (clean.Length == 0)
            throw new ArgumentException("snapshot name has no usable characters: " + name);
        if (clean.Length > 80) clean = clean.Substring(0, 80).Trim();
        return clean;
    }

    private static string SnapshotPath(string configPath, string name)
    {
        return Path.Combine(SnapshotDir(configPath), SanitizeName(name) + ".json");
    }

    /// <summary>Save the current config under a name (overwrites same name). Returns the file path.</summary>
    public static string Save(string configPath, string name)
    {
        string target = SnapshotPath(configPath, name);
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        // Load first so a missing config still snapshots the default layout.
        AppConfig cfg = ConfigStore.Load(configPath);
        string temp = target + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, ConfigStore.Serialize(cfg) + "\n",
                new System.Text.UTF8Encoding(false));
            if (File.Exists(target)) File.Replace(temp, target, null);
            else File.Move(temp, target);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
        return target;
    }

    /// <summary>Snapshot names, alphabetically.</summary>
    public static List<string> List(string configPath)
    {
        List<string> names = new List<string>();
        string dir = SnapshotDir(configPath);
        try
        {
            if (Directory.Exists(dir))
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
                    names.Add(Path.GetFileNameWithoutExtension(file));
            }
        }
        catch
        {
            // An unreadable snapshots folder reads as empty.
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public static bool Exists(string configPath, string name)
    {
        try { return File.Exists(SnapshotPath(configPath, name)); }
        catch { return false; }
    }

    /// <summary>
    /// Replace the live config with a snapshot. The pre-restore config is kept
    /// as config.json.bak by ConfigStore.Save. False when missing or corrupt.
    /// </summary>
    public static bool Restore(string configPath, string name)
    {
        string source;
        try { source = SnapshotPath(configPath, name); }
        catch { return false; }
        if (!File.Exists(source)) return false;
        AppConfig cfg;
        string error;
        string json;
        try { json = File.ReadAllText(source, System.Text.Encoding.UTF8); }
        catch { return false; }
        if (!ConfigStore.TryParse(json, out cfg, out error)) return false;
        ConfigStore.Backup(configPath);
        ConfigStore.Save(configPath, cfg);
        return true;
    }

    public static bool Delete(string configPath, string name)
    {
        string target;
        try { target = SnapshotPath(configPath, name); }
        catch { return false; }
        if (!File.Exists(target)) return false;
        File.Delete(target);
        return true;
    }
}
