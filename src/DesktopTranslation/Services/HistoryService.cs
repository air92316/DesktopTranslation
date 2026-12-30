using System.IO;
using System.Text.Json;
using DesktopTranslation.Helpers;
using DesktopTranslation.Models;

namespace DesktopTranslation.Services;

/// <summary>
/// The latest translations, oldest first. Given a file they survive a restart; the file is encrypted for the
/// current Windows user, because people translate private mail as well.
/// </summary>
public class HistoryService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { IgnoreReadOnlyProperties = true };

    private readonly List<TranslationHistoryEntry> _entries = new();
    private readonly int _maxEntries;
    private readonly string? _filePath;

    public HistoryService(int maxEntries = 50, string? filePath = null)
    {
        _maxEntries = maxEntries;
        _filePath = filePath;
        ReadFile();
    }

    public IReadOnlyList<TranslationHistoryEntry> GetAll() => _entries.AsReadOnly();

    /// <param name="replaceNewest">The text is a further edit of the newest entry, which would otherwise fill the list with half sentences.</param>
    public void Add(TranslationHistoryEntry entry, bool replaceNewest = false)
    {
        if (replaceNewest && _entries.Count > 0)
            _entries.RemoveAt(_entries.Count - 1);

        // The same text again moves to the top instead of appearing twice.
        _entries.RemoveAll(old => old is not null && entry is not null
            && old.SourceText == entry.SourceText && old.TargetLanguage == entry.TargetLanguage);

        _entries.Add(entry!);
        while (_entries.Count > _maxEntries)
            _entries.RemoveAt(0);
        WriteFile();
    }

    public void Clear()
    {
        _entries.Clear();
        WriteFile();
    }

    private void ReadFile()
    {
        if (_filePath is null || !File.Exists(_filePath))
            return;

        try
        {
            var json = DataProtectionHelper.Unprotect(File.ReadAllText(_filePath));
            if (json.Length > 0)
                _entries.AddRange(JsonSerializer.Deserialize<List<TranslationHistoryEntry>>(json, JsonOptions) ?? new());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Warn("history", "could not be read, starting empty", ex);
        }
    }

    private void WriteFile()
    {
        if (_filePath is null)
            return;

        try
        {
            SafeFile.WriteAllText(_filePath, DataProtectionHelper.Protect(JsonSerializer.Serialize(_entries, JsonOptions)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("history", "could not be saved", ex);
        }
    }
}
