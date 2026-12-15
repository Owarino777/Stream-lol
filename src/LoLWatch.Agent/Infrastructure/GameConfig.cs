using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoLWatch.Agent.Infrastructure;

internal enum GameConfigResult { Unchanged, Enabled, PersistedOnly, Unavailable }

internal static class GameConfig
{
    private const string Setting = "EnableReplayApi";
    private const string BackupSuffix = ".lolwatch-sauvegarde";
    private const int MaxBytes = 1024 * 1024;

    internal static GameConfigResult Enable(string directory)
    {
        try
        {
            var cfgPath = Path.Combine(directory, "game.cfg");
            var jsonPath = Path.Combine(directory, "PersistedSettings.json");
            var cfg = Read(cfgPath);
            // Some installations have no synchronised settings file: game.cfg alone is then enough.
            var json = File.Exists(jsonPath) ? Read(jsonPath) : null;
            var updatedCfg = Edit(cfg, Encoding.Latin1, EnableInGeneral);
            var updatedJson = json is null ? null : EditSettings(json);
            if (updatedCfg?.Length > MaxBytes || updatedJson?.Length > MaxBytes) return GameConfigResult.Unavailable;

            // Both originals must be safe before we replace either file.
            if (updatedCfg is not null) Backup(cfgPath, cfg);
            if (updatedJson is not null) Backup(jsonPath, json!);
            if (updatedCfg is not null) WriteAtomically(cfgPath, updatedCfg, cfg);
            if (updatedJson is not null) WriteAtomically(jsonPath, updatedJson, json);
            return updatedCfg is not null ? GameConfigResult.Enabled :
                updatedJson is not null ? GameConfigResult.PersistedOnly : GameConfigResult.Unchanged;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return GameConfigResult.Unavailable;
        }
    }

    private static byte[] Read(string path)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
            throw new IOException();
        using var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var length = file.Length;
        if (length > MaxBytes) throw new IOException();
        var bytes = new byte[length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static void Backup(string path, byte[] bytes)
    {
        var backup = path + BackupSuffix;
        if (!File.Exists(backup)) WriteAtomically(path, bytes, original: null);
        else if (File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
    }

    private static void WriteAtomically(string path, byte[] bytes, byte[]? original)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = File.GetUnixFileMode(path);
        try
        {
            using (var file = new FileStream(temporary, options)) file.Write(bytes);
            if (original is null) File.Move(temporary, path + BackupSuffix);
            else
            {
                // The client may have rewritten its settings while we were preparing the files.
                if (!original.AsSpan().SequenceEqual(Read(path))) throw new IOException();
                File.Replace(temporary, path, null);
            }
        }
        finally { File.Delete(temporary); }
    }

    private static readonly Encoding[] WithBom =
    [
        new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
        new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true), new UTF8Encoding(true, true)
    ];

    // Without a BOM, edit the ASCII keys of game.cfg through a lossless one-byte mapping.
    private static byte[]? Edit(byte[] bytes, Encoding fallback, Func<string, string?> transform)
    {
        var encoding = WithBom.FirstOrDefault(e => bytes.AsSpan().StartsWith(e.Preamble)) ?? fallback;
        var text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
        var updated = transform(text);
        return updated is null || updated == text ? null : [.. encoding.Preamble, .. encoding.GetBytes(updated)];
    }

    private static string? EnableInGeneral(string text)
    {
        const string entry = Setting + "=1";
        const string section = "[General]";
        if (text.Contains('\0')) throw new IOException(); // Avoid appending ASCII to unknown binary or wide encodings.
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var headerEnd = -1;
        for (var start = 0; start < text.Length;)
        {
            var end = text.IndexOf('\n', start);
            if (end < 0) end = text.Length;
            var line = text.AsSpan(start, end - start);
            var comment = line.IndexOfAny(';', '#');
            if (comment >= 0) line = line[..comment];
            line = line.TrimEnd();
            if (line.TrimStart().StartsWith("[", StringComparison.Ordinal))
            {
                if (headerEnd >= 0) break;
                if (line.TrimStart().Equals(section, StringComparison.OrdinalIgnoreCase)) headerEnd = end;
            }
            else if (headerEnd >= 0)
            {
                var separator = line.IndexOf('=');
                if (separator >= 0 && line[..separator].Trim().Equals(Setting, StringComparison.OrdinalIgnoreCase))
                {
                    var value = line[(separator + 1)..].TrimStart();
                    if (value.SequenceEqual("1")) return null;
                    var position = start + line.Length - value.Length;
                    return text.Remove(position, value.Length).Insert(position, "1");
                }
            }
            start = end + 1;
        }

        if (headerEnd == text.Length) return text + newline + entry;
        if (headerEnd >= 0) return text.Insert(headerEnd + 1, entry + newline);
        var separated = text.Length == 0 || text.EndsWith('\n');
        return text + (separated ? "" : newline) + section + newline + entry + (separated ? newline : "");
    }

    private static byte[]? EditSettings(byte[] bytes)
    {
        try { return Edit(bytes, new UTF8Encoding(false, true), EnablePersisted); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            return null; // An invalid or unfamiliar settings file must be left intact.
        }
    }

    private static string? EnablePersisted(string text)
    {
        static JsonNode? Named(JsonArray items, string name) =>
            items.SingleOrDefault(item => string.Equals(item?["name"]?.GetValue<string>(), name, StringComparison.OrdinalIgnoreCase));

        var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (root?["files"] is not JsonArray files
            || Named(files, "Game.cfg")?["sections"] is not JsonArray sections
            || Named(sections, "General")?["settings"] is not JsonArray settings
            || settings.Any(item => item?["name"] is not JsonValue || item["value"] is not JsonValue))
            return null;

        if (Named(settings, Setting) is { } existing)
        {
            if (existing["value"]!.AsValue().TryGetValue<string>(out var value) && value == "1") return null;
            existing["value"] = "1";
        }
        else settings.Add(new JsonObject { ["name"] = Setting, ["value"] = "1" });
        return root.ToJsonString();
    }
}
