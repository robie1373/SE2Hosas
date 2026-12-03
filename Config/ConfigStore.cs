using System.Text.Json.Nodes;
using SE2Hosas.Flight;
using SE2Hosas.Input;

namespace SE2Hosas.Config;

/// <summary>
/// The player's files, in %APPDATA%\SpaceEngineers2\Hosas (outside the plugin folder, so installing
/// a new version never touches them):
///   bindings.json         active device set + keyboard keys for plugin-only actions
///   settings.json         global tuning
///   devicesets\*.json     one file per controller setup (devices, bindings, its own tuning)
///   history\...           every version of each of those (VersionedFile)
/// Reads never write; a file that can't be read is reported and the last good version stays in use.
/// Defaults are written only where a file (or the devicesets folder) doesn't exist yet.
/// </summary>
public static class ConfigStore
{
    public static string Root { get; private set; } = "";
    public static string BindingsPath => Path.Combine(Root, "bindings.json");
    public static string SettingsPath => Path.Combine(Root, "settings.json");
    public static string DeviceSetsDir => Path.Combine(Root, "devicesets");
    public static string DeviceSetPath(string id) => Path.Combine(DeviceSetsDir, id + ".json");

    public sealed record Loaded(BindingConfig Bindings, JsonObject? Global, List<string> Problems);

    /// <summary>Sets up the folder; writes defaults only for what doesn't exist. Returns notes for the log.</summary>
    public static List<string> Init()
    {
        var notes = new List<string>();
        Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "Hosas");
        VersionedFile.Root = Root;
        Directory.CreateDirectory(Root);
        if (!Directory.Exists(DeviceSetsDir))
        {
            Directory.CreateDirectory(DeviceSetsDir);
            foreach (var (id, set) in BuiltInDeviceSets.All())
                if (VersionedFile.Write(DeviceSetPath(id), set.ToJson(), "built-in default") is string err) notes.Add($"Couldn't write built-in device set {id}: {err}");
            notes.Add("First run: wrote the built-in device sets.");
        }
        if (!File.Exists(BindingsPath) && VersionedFile.Write(BindingsPath, TopBindings.Defaults().ToJson(), "default") is string e1)
            notes.Add($"Couldn't write bindings.json: {e1}");
        if (!File.Exists(SettingsPath) && VersionedFile.Write(SettingsPath, Tuning.ToJson(new Tuning().Values(perDeviceSet: false)), "default") is string e2)
            notes.Add($"Couldn't write settings.json: {e2}");
        return notes;
    }

    /// <summary>Changes whenever any of the files changes, appears or disappears (checked once a second).</summary>
    public static string Signature()
    {
        static string S(string p) { try { return File.Exists(p) ? File.GetLastWriteTimeUtc(p).Ticks.ToString() : "-"; } catch { return "?"; } }
        string sets = "";
        try { if (Directory.Exists(DeviceSetsDir)) sets = string.Join("|", Directory.GetFiles(DeviceSetsDir, "*.json").OrderBy(f => f).Select(f => Path.GetFileName(f) + ":" + S(f))); }
        catch { }
        return $"{S(BindingsPath)};{S(SettingsPath)};{sets}";
    }

    public static Loaded Load(BindingConfig previous, JsonObject? previousGlobal)
    {
        var problems = new List<string>();

        TopBindings top;
        try { top = TopBindings.Parse(VersionedFile.Read(BindingsPath) ?? throw new FileNotFoundException("missing")); }
        catch (Exception ex)
        {
            bool havePrevious = previous != BindingConfig.Empty;
            problems.Add($"bindings.json: {ex.Message}. {(havePrevious ? "Still using the last good version" : "Using the built-in default in memory")}; the file is untouched.");
            top = havePrevious ? previous.Top : TopBindings.Defaults();
        }

        var infos = new List<DeviceSetInfo>();
        var sets = new Dictionary<string, DeviceSet>(StringComparer.OrdinalIgnoreCase);
        string[] files = Directory.Exists(DeviceSetsDir) ? Directory.GetFiles(DeviceSetsDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
        foreach (var f in files)
        {
            string id = Path.GetFileNameWithoutExtension(f);
            try
            {
                var s = DeviceSet.Parse(VersionedFile.Read(f) ?? throw new FileNotFoundException("missing"));
                if (s.Name.Length == 0) s.Name = id;
                sets[id] = s;
                infos.Add(new DeviceSetInfo(id, s.Name, null));
            }
            catch (Exception ex)
            {
                infos.Add(new DeviceSetInfo(id, id, ex.Message));
                problems.Add($"devicesets/{id}.json: {ex.Message}. The file is untouched.");
            }
        }

        string activeId = top.ActiveDeviceSet;
        DeviceSet? active;
        if (sets.TryGetValue(activeId, out var a)) active = a;
        else if (infos.Any(i => i.Id.Equals(activeId, StringComparison.OrdinalIgnoreCase)) && previous.ActiveId.Equals(activeId, StringComparison.OrdinalIgnoreCase) && previous.Active != null)
        {
            active = previous.Active;   // its file is broken right now: keep flying the last good version
            problems.Add($"Still using the last good version of '{activeId}'.");
        }
        else
        {
            if (activeId.Length > 0) problems.Add($"Device set '{activeId}' not found; using the first one that reads.");
            var first = infos.FirstOrDefault(i => i.Error == null);
            activeId = first?.Id ?? "";
            active = first != null ? sets[first.Id] : null;
        }

        JsonObject? global;
        try { global = JsonNode.Parse(VersionedFile.Read(SettingsPath) ?? "{}") as JsonObject ?? throw new FormatException("not a JSON object"); }
        catch (Exception ex)
        {
            problems.Add($"settings.json: {ex.Message}. {(previousGlobal != null ? "Still using the last good version" : "Using defaults")}; the file is untouched.");
            global = previousGlobal;
        }

        return new Loaded(new BindingConfig(top, active, activeId, infos), global, problems);
    }

    public static string? WriteTop(TopBindings top, string reason) => VersionedFile.Write(BindingsPath, top.ToJson(), reason);
    public static string? WriteDeviceSet(string id, DeviceSet set, string reason) => VersionedFile.Write(DeviceSetPath(id), set.ToJson(), reason);
    public static string? WriteSettings(JsonObject global, string reason) => VersionedFile.Write(SettingsPath, Tuning.ToJson(global), reason);

    public sealed record RestorableFile(string File, bool Unreadable);

    /// <summary>
    /// The files that can be restored from the tuning page, relative to Root: only the ones in play
    /// (bindings.json, settings.json, the active device set), plus any device set that won't parse so
    /// it can be repaired. To restore another set, switch to it first. Every set's history stays on
    /// disk regardless.
    /// </summary>
    public static List<RestorableFile> HistoryFiles(BindingConfig b)
    {
        var l = new List<RestorableFile> { new("bindings.json", false), new("settings.json", false) };
        if (b.Active != null && b.ActiveId.Length > 0) l.Add(new($"devicesets/{b.ActiveId}.json", false));
        foreach (var i in b.Available.Where(i => i.Error != null && !i.Id.Equals(b.ActiveId, StringComparison.OrdinalIgnoreCase)))
            l.Add(new($"devicesets/{i.Id}.json", true));
        return l;
    }

    /// <summary>Full path for a relative name from <see cref="HistoryFiles"/>, or null if it isn't one.</summary>
    public static string? ResolveHistoryFile(BindingConfig b, string rel) =>
        HistoryFiles(b).FirstOrDefault(f => f.File.Equals(rel, StringComparison.OrdinalIgnoreCase)) is RestorableFile ok ? Path.Combine(Root, ok.File.Replace('/', Path.DirectorySeparatorChar)) : null;
}
