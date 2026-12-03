using System.Text;

namespace SE2Hosas.Config;

/// <summary>
/// Every settings or bindings file the plugin reads or writes goes through here, so no version of
/// it is ever lost: history\&lt;file&gt;\ keeps a copy of every content the file has had (the newest
/// copy is the current content), including hand edits, which are copied the first time the plugin
/// sees them. Writes are atomic (temp file, then replace). Nothing here deletes history: cleanup is
/// the player's until a "keep last N" setting exists.
/// </summary>
public static class VersionedFile
{
    /// <summary>The config folder (%APPDATA%\SpaceEngineers2\Hosas).</summary>
    public static string Root { get; set; } = "";
    public static string HistoryRoot => Path.Combine(Root, "history");

    private static readonly UTF8Encoding Utf8 = new(false);

    public sealed record Entry(string Name, DateTime Time, string Reason);

    /// <summary>Path relative to Root, with forward slashes: "bindings.json", "devicesets/xbox-pad.json".</summary>
    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static string HistoryDir(string path)
    {
        string rel = Path.GetRelativePath(Root, path);
        return Path.Combine(HistoryRoot, Path.ChangeExtension(rel, null));
    }

    /// <summary>Reads the file, first copying it to history if this content isn't there yet (hand edits). Null if missing.</summary>
    public static string? Read(string path, string reason = "edited outside the plugin")
    {
        if (!File.Exists(path)) return null;
        string text = File.ReadAllText(path, Utf8);
        Snapshot(path, text, reason);
        return text;
    }

    /// <summary>
    /// Writes the file atomically and records the new content in history. The content on disk before
    /// the write is recorded first if history doesn't have it. Same content = nothing written.
    /// Returns null on success, else the error.
    /// </summary>
    public static string? Write(string path, string text, string reason)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path))
            {
                string old = File.ReadAllText(path, Utf8);
                if (old == text) return null;
                Snapshot(path, old, "edited outside the plugin");
            }
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, Utf8);
            File.Move(tmp, path, overwrite: true);
            Snapshot(path, text, reason);
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Versions of a file, newest first.</summary>
    public static List<Entry> List(string path)
    {
        var dir = HistoryDir(path);
        if (!Directory.Exists(dir)) return new();
        return Directory.GetFiles(dir, "*.json").Select(f => Path.GetFileName(f)).OrderByDescending(StampOf, StringComparer.Ordinal)
            .Select(n => new Entry(n, ParseTime(n), ParseReason(n))).ToList();
    }

    /// <summary>Puts an old version back (itself a new, versioned write). Null on success, else the error.</summary>
    public static string? Restore(string path, string entryName)
    {
        if (entryName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || entryName.Contains("..")) return "bad version name";
        string src = Path.Combine(HistoryDir(path), entryName);
        if (!File.Exists(src)) return "no such version";
        return Write(path, File.ReadAllText(src, Utf8), "restored " + Path.GetFileNameWithoutExtension(entryName).Split('_')[0]);
    }

    private static void Snapshot(string path, string text, string reason)
    {
        var dir = HistoryDir(path);
        Directory.CreateDirectory(dir);
        var newest = Directory.GetFiles(dir, "*.json").OrderByDescending(f => StampOf(Path.GetFileName(f)), StringComparer.Ordinal).FirstOrDefault();
        if (newest != null && File.ReadAllText(newest, Utf8) == text) return;
        // Stamps only ever go up (same millisecond, or the clock going back at DST, bumps by 1 ms),
        // so sorting by name is sorting by age and the newest entry is always the current content.
        var t = DateTime.Now;
        string last = newest != null ? StampOf(Path.GetFileName(newest)) : "";
        string stamp;
        while (string.CompareOrdinal(stamp = t.ToString("yyyyMMdd-HHmmss-fff"), last) <= 0) t = t.AddMilliseconds(1);
        File.WriteAllText(Path.Combine(dir, $"{stamp}_{Slug(reason)}.json"), text, Utf8);
    }

    private static string StampOf(string name) => name.Split('_')[0];

    private static string Slug(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) ? c : '-');
        return sb.ToString().Trim('-');
    }

    private static DateTime ParseTime(string name) =>
        DateTime.TryParseExact(name.Length >= 19 ? name[..19] : name, "yyyyMMdd-HHmmss-fff", null, System.Globalization.DateTimeStyles.None, out var t) ? t : default;

    private static string ParseReason(string name)
    {
        int i = name.IndexOf('_');
        return i < 0 ? "" : Path.GetFileNameWithoutExtension(name[(i + 1)..]).Replace('-', ' ');
    }
}
