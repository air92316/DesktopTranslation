namespace DesktopTranslation.Models;

/// <param name="Engine">The service that translated it, as shown to the user (e.g. "Microsoft", "Claude").</param>
public record TranslationHistoryEntry(
    string SourceText,
    string TranslatedText,
    string SourceLanguage,
    string TargetLanguage,
    string Engine,
    DateTime Timestamp)
{
    public DateTime TimestampLocal => Timestamp.Kind == DateTimeKind.Utc
        ? Timestamp.ToLocalTime()
        : Timestamp;

    // Condensed timestamp for history meta: same-day shows HH:mm; other days add MM/dd.
    // Re-evaluated per ListBox rebind (RefreshHistoryList), which suffices for practical use.
    public string TimestampDisplay
    {
        get
        {
            var local = TimestampLocal;
            return local.Date == DateTime.Today
                ? local.ToString("HH:mm")
                : local.ToString("MM/dd HH:mm");
        }
    }
}
