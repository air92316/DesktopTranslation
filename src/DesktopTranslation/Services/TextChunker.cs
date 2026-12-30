namespace DesktopTranslation.Services;

/// <param name="Separator">The white space that followed the chunk in the original text.</param>
internal readonly record struct TextChunk(string Text, string Separator);

/// <summary>
/// Splits a long text into pieces a service accepts, at a line or sentence end wherever possible
/// so that no sentence is translated in two halves.
/// </summary>
internal static class TextChunker
{
    private const string SentenceEnds = "。！？；";
    private const string LatinSentenceEnds = ".!?";
    private const string ClauseEnds = "，、,;:：";

    public static IReadOnlyList<TextChunk> Split(string text, int maxLength)
    {
        var chunks = new List<TextChunk>();
        var start = 0;
        while (start < text.Length)
        {
            var end = FindEnd(text, start, maxLength);

            var trimmedEnd = end;
            while (trimmedEnd > start && char.IsWhiteSpace(text[trimmedEnd - 1]))
                trimmedEnd--;

            var next = end;
            while (next < text.Length && char.IsWhiteSpace(text[next]))
                next++;

            chunks.Add(new TextChunk(text[start..trimmedEnd], text[trimmedEnd..next]));
            start = next;
        }
        return chunks;
    }

    private static int FindEnd(string text, int start, int maxLength)
    {
        if (text.Length - start <= maxLength)
            return text.Length;

        // A break in the first half would leave a needlessly small piece: prefer a weaker break further on.
        var window = text.AsSpan(start, maxLength);
        var earliest = maxLength / 2;

        var line = window.LastIndexOf('\n');
        if (line >= earliest)
            return start + line + 1;

        for (var i = window.Length - 1; i >= earliest; i--)
        {
            var endsSentence = SentenceEnds.Contains(window[i])
                || (LatinSentenceEnds.Contains(window[i]) && char.IsWhiteSpace(text[start + i + 1]));
            if (endsSentence)
                return start + i + 1;
        }

        for (var i = window.Length - 1; i >= earliest; i--)
        {
            if (char.IsWhiteSpace(window[i]) || ClauseEnds.Contains(window[i]))
                return start + i + 1;
        }

        // Nothing to hold on to: cut anywhere, except through the middle of an emoji.
        return start + (char.IsHighSurrogate(window[^1]) ? maxLength - 1 : maxLength);
    }
}
