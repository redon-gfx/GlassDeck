using System.Text;
using System.Text.RegularExpressions;

namespace GlassDeck.Core;

/// <summary>
/// Decides what a fence shows. Smart fences are a live saved search over one or
/// more root folders; folder fences mirror a real folder; file fences list the
/// paths they reference. Nothing here ever moves a file.
/// </summary>
public static class RuleEngine
{
    // Hard bounds so a smart fence pointed at a huge tree stays cheap.
    private const int MaxVisitedEntries = 30000;
    private const int MaxFolderEntries = 1000;

    private static readonly HashSet<string> ImageExts = ExtSet(
        "png jpg jpeg gif bmp webp svg ico tif tiff heic heif avif raw cr2 nef dng psd ai");
    private static readonly HashSet<string> DocumentExts = ExtSet(
        "pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt md csv tsv epub mobi tex pages numbers key");
    private static readonly HashSet<string> AudioExts = ExtSet(
        "mp3 wav flac ogg m4a aac wma opus aiff mid midi");
    private static readonly HashSet<string> VideoExts = ExtSet(
        "mp4 mkv avi mov wmv webm m4v mpg mpeg 3gp flv ts");
    private static readonly HashSet<string> ArchiveExts = ExtSet(
        "zip rar 7z tar gz bz2 xz zst iso img dmg cab");
    private static readonly HashSet<string> ProgramExts = ExtSet(
        "exe msi com bat cmd ps1 vbs js msc appref-ms");
    private static readonly HashSet<string> ShortcutExts = ExtSet("lnk url webloc");

    private static HashSet<string> ExtSet(string spaceSeparated)
    {
        return new HashSet<string>(spaceSeparated.Split(' '), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Classify a path into one of RuleKinds. Works for missing paths too (by extension).</summary>
    public static string KindOf(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return RuleKinds.File;
        string expanded = Environment.ExpandEnvironmentVariables(path.Trim());
        try
        {
            if (Directory.Exists(expanded)) return RuleKinds.Folder;
        }
        catch
        {
            // Fall through to extension-based classification.
        }
        string ext = ExtensionOf(expanded);
        if (ext.Length == 0) return RuleKinds.File;
        if (ShortcutExts.Contains(ext)) return RuleKinds.Shortcut;
        if (ImageExts.Contains(ext)) return RuleKinds.Image;
        if (DocumentExts.Contains(ext)) return RuleKinds.Document;
        if (AudioExts.Contains(ext)) return RuleKinds.Audio;
        if (VideoExts.Contains(ext)) return RuleKinds.Video;
        if (ArchiveExts.Contains(ext)) return RuleKinds.Archive;
        if (ProgramExts.Contains(ext)) return RuleKinds.Program;
        return RuleKinds.File;
    }

    public static string ExtensionOf(string path)
    {
        if (string.IsNullOrEmpty(path)) return "";
        string ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return "";
        return ext.TrimStart('.').ToLowerInvariant();
    }

    /// <summary>Pure predicate: does this path satisfy the rule at the given instant?</summary>
    public static bool Matches(string path, SmartRule rule, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (rule == null) return true;

        string expanded = Environment.ExpandEnvironmentVariables(path.Trim());
        string name = Path.GetFileName(expanded.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (name.Length == 0) name = expanded;

        if (rule.Extensions != null && rule.Extensions.Count > 0)
        {
            string ext = ExtensionOf(name);
            bool ok = false;
            foreach (string wanted in rule.Extensions)
            {
                if (string.IsNullOrWhiteSpace(wanted)) continue;
                string w = wanted.Trim().TrimStart('.').ToLowerInvariant();
                if (w == ext) { ok = true; break; }
            }
            if (!ok) return false;
        }

        if (!string.IsNullOrEmpty(rule.NameContains) &&
            name.IndexOf(rule.NameContains, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (!string.IsNullOrEmpty(rule.Wildcard) && !WildcardMatch(name, rule.Wildcard))
            return false;

        if (rule.Kinds != null && rule.Kinds.Count > 0)
        {
            string kind = KindOf(expanded);
            bool ok = false;
            foreach (string wanted in rule.Kinds)
            {
                if (string.IsNullOrWhiteSpace(wanted)) continue;
                string w = wanted.Trim().ToLowerInvariant();
                // "file" is the umbrella: any non-folder counts.
                if (w == kind || (w == RuleKinds.File && kind != RuleKinds.Folder))
                {
                    ok = true;
                    break;
                }
            }
            if (!ok) return false;
        }

        bool needsStat = rule.MinSizeBytes.HasValue || rule.MaxSizeBytes.HasValue ||
                         rule.ModifiedWithinDays.HasValue;
        if (needsStat)
        {
            FileInfo info;
            try
            {
                info = new FileInfo(expanded);
                if (!info.Exists) return false;
            }
            catch
            {
                return false;
            }
            if (rule.MinSizeBytes.HasValue && info.Length < rule.MinSizeBytes.Value) return false;
            if (rule.MaxSizeBytes.HasValue && info.Length > rule.MaxSizeBytes.Value) return false;
            if (rule.ModifiedWithinDays.HasValue)
            {
                DateTime cutoff = nowUtc.AddDays(-Math.Abs(rule.ModifiedWithinDays.Value));
                if (info.LastWriteTimeUtc < cutoff) return false;
            }
        }
        return true;
    }

    /// <summary>Wildcard match (* and ?) against a file name, case-insensitive, fully anchored.</summary>
    public static bool WildcardMatch(string name, string pattern)
    {
        if (name == null || pattern == null) return false;
        StringBuilder sb = new StringBuilder();
        sb.Append('^');
        foreach (char c in pattern)
        {
            if (c == '*') sb.Append(".*");
            else if (c == '?') sb.Append('.');
            else sb.Append(Regex.Escape(c.ToString()));
        }
        sb.Append('$');
        try
        {
            return Regex.IsMatch(name, sb.ToString(),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The paths a fence should display right now, folders first then by name.</summary>
    public static List<string> Evaluate(Fence fence)
    {
        List<string> result = new List<string>();
        if (fence == null) return result;
        string kind = FenceKinds.Normalize(fence.Kind);

        if (kind == FenceKinds.Folder)
        {
            string folder = Expand(fence.FolderPath);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                foreach (string entry in ListVisible(folder))
                {
                    result.Add(entry);
                    if (result.Count >= MaxFolderEntries) break;
                }
            }
            return SortPaths(result);
        }

        if (kind == FenceKinds.Smart)
        {
            SmartRule rule = fence.Rule ?? new SmartRule();
            int maxResults = rule.MaxResults > 0 ? rule.MaxResults : 200;
            DateTime nowUtc = DateTime.UtcNow;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int visited = 0;

            if (fence.Roots != null)
            {
                foreach (string rootRaw in fence.Roots)
                {
                    string root = Expand(rootRaw);
                    if (string.IsNullOrEmpty(root)) continue;
                    if (File.Exists(root))
                    {
                        if (Matches(root, rule, nowUtc) && seen.Add(root))
                            result.Add(root);
                        continue;
                    }
                    if (!Directory.Exists(root)) continue;

                    // Iterative DFS: no recursion depth surprises on deep trees.
                    Stack<string> stack = new Stack<string>();
                    stack.Push(root);
                    while (stack.Count > 0 && visited < MaxVisitedEntries)
                    {
                        string dir = stack.Pop();
                        foreach (string entry in ListVisible(dir))
                        {
                            visited++;
                            if (visited >= MaxVisitedEntries) break;
                            bool isDir = Directory.Exists(entry);
                            if (Matches(entry, rule, nowUtc) && seen.Add(entry))
                                result.Add(entry);
                            if (isDir && rule.Recursive && !IsReparsePoint(entry))
                                stack.Push(entry);
                        }
                    }
                }
            }

            result = SortPaths(result);
            if (result.Count > maxResults)
                result = result.GetRange(0, maxResults);
            return result;
        }

        // files / notes / clock: referenced items that still exist, in stored order.
        if (fence.Items != null)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string item in fence.Items)
            {
                string expanded = Expand(item);
                if (string.IsNullOrEmpty(expanded)) continue;
                if ((File.Exists(expanded) || Directory.Exists(expanded)) && seen.Add(expanded))
                    result.Add(expanded);
            }
        }
        return result;
    }

    public static string Expand(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        return Environment.ExpandEnvironmentVariables(path.Trim());
    }

    /// <summary>Visible (non-hidden, non-system) entries of one directory; errors yield nothing.</summary>
    internal static List<string> ListVisible(string dir)
    {
        List<string> entries = new List<string>();
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
            {
                if (IsHiddenOrSystem(entry)) continue;
                entries.Add(entry);
            }
        }
        catch
        {
            // Access denied / vanished folder: an empty fence, not a crash.
        }
        return entries;
    }

    internal static bool IsHiddenOrSystem(string path)
    {
        try
        {
            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.Hidden) != 0) return true;
            if ((attrs & FileAttributes.System) != 0) return true;
        }
        catch
        {
            return true;
        }
        // Dotfiles count as hidden on every platform.
        string name = Path.GetFileName(path.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return name.Length > 1 && name[0] == '.';
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return true;
        }
    }

    internal static List<string> SortPaths(List<string> paths)
    {
        paths.Sort(delegate (string a, string b)
        {
            bool aDir = Directory.Exists(a);
            bool bDir = Directory.Exists(b);
            if (aDir != bDir) return aDir ? -1 : 1;
            int byName = string.Compare(
                Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
            if (byName != 0) return byName;
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        });
        return paths;
    }
}
