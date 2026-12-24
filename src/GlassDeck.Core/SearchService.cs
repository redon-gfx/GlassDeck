using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace GlassDeck.Core;

public class SearchHit
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string FenceTitle { get; set; } = "";
    public string PanelId { get; set; } = "";
    public string TabId { get; set; } = "";
    public string Source { get; set; } = "fence"; // fence | everything | folders
}

/// <summary>
/// Find-as-you-type search: first inside the fences, optionally across the
/// whole PC via voidtools Everything's es.exe when present, else a bounded
/// walk of the user's main folders. Matching ignores case and accents.
/// </summary>
public static class SearchService
{
    private const int MaxVisitedEntries = 30000;
    private const int MaxDepth = 8;

    public static List<SearchHit> SearchFences(AppConfig cfg, string query, int limit)
    {
        List<SearchHit> hits = new List<SearchHit>();
        if (cfg == null || cfg.Panels == null || string.IsNullOrWhiteSpace(query))
            return hits;
        if (limit <= 0) limit = 50;
        string needle = NormalizeText(query.Trim());

        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<KeyValuePair<int, SearchHit>> scored = new List<KeyValuePair<int, SearchHit>>();

        foreach (Panel panel in cfg.Panels)
        {
            if (panel.Tabs == null) continue;
            foreach (Fence fence in panel.Tabs)
            {
                string kind = FenceKinds.Normalize(fence.Kind);
                if (kind == FenceKinds.Notes || kind == FenceKinds.Clock ||
                    kind == FenceKinds.Calendar) continue;
                foreach (string path in RuleEngine.Evaluate(fence))
                {
                    string name = Path.GetFileName(path.TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (name.Length == 0) name = path;
                    int score = Score(name, path, query);
                    if (score < 0) continue;
                    if (!seen.Add(path)) continue;
                    scored.Add(new KeyValuePair<int, SearchHit>(score, new SearchHit
                    {
                        Path = path,
                        Name = name,
                        FenceTitle = fence.Title ?? "",
                        PanelId = panel.Id ?? "",
                        TabId = fence.Id ?? "",
                        Source = "fence"
                    }));
                }
            }
        }

        scored.Sort(delegate (KeyValuePair<int, SearchHit> a, KeyValuePair<int, SearchHit> b)
        {
            int byScore = a.Key.CompareTo(b.Key);
            if (byScore != 0) return byScore;
            return string.Compare(a.Value.Name, b.Value.Name, StringComparison.OrdinalIgnoreCase);
        });
        foreach (KeyValuePair<int, SearchHit> pair in scored)
        {
            hits.Add(pair.Value);
            if (hits.Count >= limit) break;
        }
        return hits;
    }

    /// <summary>
    /// Whole-PC search through Everything's command-line client (es.exe).
    /// Everything must be installed and running; any failure returns empty.
    /// </summary>
    public static List<string> SearchEverything(string esPath, string query, int limit)
    {
        List<string> results = new List<string>();
        if (string.IsNullOrWhiteSpace(query)) return results;
        if (limit <= 0) limit = 50;
        string exe = string.IsNullOrWhiteSpace(esPath) ? FindEverything() : RuleEngine.Expand(esPath);
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return results;

        try
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-n");
            psi.ArgumentList.Add(limit.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add(query.Trim());

            using (Process proc = Process.Start(psi))
            {
                if (proc == null) return results;
                Task<string> outputTask = proc.StandardOutput.ReadToEndAsync();
                Task<string> errorTask = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(5000))
                {
                    try { proc.Kill(); } catch { }
                    return results;
                }
                string output = outputTask.Result;
                // Drain stderr so nothing lingers; content is not user-facing.
                try { string ignored = errorTask.Result; } catch { }
                foreach (string line in output.Split('\n'))
                {
                    string path = line.Trim().Trim('"');
                    if (path.Length > 0) results.Add(path);
                    if (results.Count >= limit) break;
                }
            }
        }
        catch
        {
            return new List<string>();
        }
        return results;
    }

    /// <summary>Bounded recursive name search under the given roots (fallback without Everything).</summary>
    public static List<string> SearchFolders(IEnumerable<string> roots, string query, int limit)
    {
        List<string> results = new List<string>();
        if (roots == null || string.IsNullOrWhiteSpace(query)) return results;
        if (limit <= 0) limit = 50;
        string needle = NormalizeText(query.Trim());
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int visited = 0;

        foreach (string rootRaw in roots)
        {
            string root = RuleEngine.Expand(rootRaw);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;

            // Stack of (directory, depth).
            Stack<KeyValuePair<string, int>> stack = new Stack<KeyValuePair<string, int>>();
            stack.Push(new KeyValuePair<string, int>(root, 0));
            while (stack.Count > 0 && visited < MaxVisitedEntries)
            {
                KeyValuePair<string, int> current = stack.Pop();
                foreach (string entry in RuleEngine.ListVisible(current.Key))
                {
                    visited++;
                    if (visited >= MaxVisitedEntries) break;
                    string name = Path.GetFileName(entry);
                    if (NormalizeText(name).IndexOf(needle, StringComparison.Ordinal) >= 0 &&
                        seen.Add(entry))
                    {
                        results.Add(entry);
                    }
                    if (current.Value < MaxDepth && Directory.Exists(entry))
                    {
                        try
                        {
                            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0)
                                stack.Push(new KeyValuePair<string, int>(entry, current.Value + 1));
                        }
                        catch
                        {
                            // Skip unreadable folders.
                        }
                    }
                }
            }
        }

        results.Sort(delegate (string a, string b)
        {
            int byScore = Score(Path.GetFileName(a), a, query)
                .CompareTo(Score(Path.GetFileName(b), b, query));
            if (byScore != 0) return byScore;
            return string.Compare(Path.GetFileName(a), Path.GetFileName(b),
                StringComparison.OrdinalIgnoreCase);
        });
        if (results.Count > limit)
            results = results.GetRange(0, limit);
        return results;
    }

    /// <summary>Default roots for the no-Everything whole-PC fallback.</summary>
    public static List<string> DefaultUserRoots()
    {
        List<string> roots = new List<string>();
        string home = ConfigStore.HomeDir();
        string[] names = { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos" };
        foreach (string name in names)
        {
            string path = Path.Combine(home, name);
            if (Directory.Exists(path)) roots.Add(path);
        }
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop) && !roots.Contains(desktop))
            roots.Add(desktop);
        if (roots.Count == 0 && Directory.Exists(home)) roots.Add(home);
        return roots;
    }

    /// <summary>Locate es.exe on PATH or in common install folders; "" when absent.</summary>
    public static string FindEverything()
    {
        List<string> candidates = new List<string>();

        string pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (string dir in pathEnv.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                candidates.Add(Path.Combine(dir.Trim(), "es.exe"));
            }
        }

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string home = ConfigStore.HomeDir();
        if (!string.IsNullOrEmpty(programFiles))
            candidates.Add(Path.Combine(programFiles, "Everything", "es.exe"));
        if (!string.IsNullOrEmpty(programFilesX86))
            candidates.Add(Path.Combine(programFilesX86, "Everything", "es.exe"));
        if (!string.IsNullOrEmpty(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "Programs", "Everything", "es.exe"));
            candidates.Add(Path.Combine(localAppData, "Microsoft", "WindowsApps", "es.exe"));
        }
        candidates.Add(Path.Combine(home, "scoop", "shims", "es.exe"));
        candidates.Add(Path.Combine(home, "tools", "es.exe"));
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
            candidates.Add(Path.Combine(AppContext.BaseDirectory, "es.exe"));

        foreach (string candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // Keep looking.
            }
        }
        return "";
    }

    /// <summary>
    /// Relevance rank for a result (lower is better), -1 = no match:
    /// 0 exact name, 1 exact stem, 2 name prefix, 3 word prefix inside the
    /// name, 4 substring of the name, 5 substring of the full path.
    /// Case- and accent-insensitive.
    /// </summary>
    public static int Score(string name, string path, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return -1;
        string needle = NormalizeText(query.Trim());
        string normName = NormalizeText(name ?? "");
        if (normName.Length == 0) return -1;
        if (normName == needle) return 0;
        string stem = normName;
        int dot = normName.LastIndexOf('.');
        if (dot > 0) stem = normName.Substring(0, dot);
        if (stem == needle) return 1;
        if (normName.StartsWith(needle, StringComparison.Ordinal)) return 2;
        int at = normName.IndexOf(needle, StringComparison.Ordinal);
        if (at > 0)
        {
            char before = normName[at - 1];
            if (before == ' ' || before == '-' || before == '_' || before == '.')
                return 3;
            return 4;
        }
        if (at == 0) return 2;
        string normPath = NormalizeText(path ?? "");
        if (normPath.IndexOf(needle, StringComparison.Ordinal) >= 0) return 5;
        return -1;
    }

    /// <summary>Lowercase + strip accents, so "resume" finds "Résumé.pdf".</summary>
    public static string NormalizeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string decomposed = text.Normalize(NormalizationForm.FormD);
        StringBuilder sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}
