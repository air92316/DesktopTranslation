using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopTranslation.Services;

/// <summary>
/// Text copied from a PDF, an e-mail or a terminal has a line break at the end of every printed line.
/// Free services translate each line on its own, which wrecks sentences that run over a break, so those
/// breaks are removed before sending. Real line breaks (lists, headings, code, paragraphs) are kept.
/// </summary>
internal static partial class HardWrapJoiner
{
    /// <summary>Columns (a Han character takes two). Narrower blocks are menus, lyrics or lists, not wrapped prose.</summary>
    private const int MinWrapColumns = 40;
    /// <summary>Wider blocks were never wrapped: each line is a whole paragraph.</summary>
    private const int MaxWrapColumns = 200;
    /// <summary>How full a line has to be, compared with the longest one, to have been broken for lack of room.</summary>
    private const double FullLine = 0.85;
    private const int MinWordsInProse = 4;

    private const string SentenceEnds = ".!?。！？…:：;；";
    private const string ClosingMarks = "\"'”’」』）)]】》";
    private const string CodeSigns = "{}=<>|\\";

    /// <summary>First halves of compounds that keep their hyphen when a line ends in one ("self-" + "attention").</summary>
    private static readonly HashSet<string> CompoundStarts =
        new(StringComparer.OrdinalIgnoreCase) { "self", "non", "well", "cross", "multi", "high", "low", "long", "short", "real", "so" };

    [GeneratedRegex(@"^\s*([-*+•●○▪◦‣■□◆◇►▶☐☑✓✔※>#–—]|\(?\d{1,3}[.)、）]|[（(]?[一二三四五六七八九十]{1,3}[)）、]|[A-Za-z][.)]\s)")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^\s*[^\s:：]{1,30}[:：]\s")]
    private static partial Regex Label();

    /// <summary>A line ending in one of these cannot be finished, whatever the next line starts with.</summary>
    [GeneratedRegex(@"(,|\b(the|an?|of|to|in|on|at|by|for|with|from|and|or|but|as|is|are|was|were|be|that|this|which|than|its|their|our|your|his|her|not|will|can|may|between|into|over))$", RegexOptions.IgnoreCase)]
    private static partial Regex UnfinishedEnd();

    public static string Join(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (lines.Length == 1)
            return text;

        var result = new StringBuilder(text.Length);
        var paragraphColumns = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (i == 0 || string.IsNullOrWhiteSpace(lines[i - 1]))
                paragraphColumns = LongestLine(lines, i);

            var line = lines[i];
            if (i + 1 < lines.Length && IsWrapped(line, lines[i + 1], paragraphColumns))
            {
                AppendJoined(result, line.TrimEnd(), lines[i + 1].TrimStart());
                lines[i + 1] = lines[i + 1].TrimStart();
            }
            else
            {
                result.Append(line);
                if (i + 1 < lines.Length)
                    result.Append('\n');
            }
        }
        return result.ToString();
    }

    private static int LongestLine(string[] lines, int start)
    {
        var longest = 0;
        for (var i = start; i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]); i++)
            longest = Math.Max(longest, Columns(lines[i].Trim()));
        return longest;
    }

    private static bool IsWrapped(string line, string next, int paragraphColumns)
    {
        if (paragraphColumns is < MinWrapColumns or > MaxWrapColumns)
            return false;

        var current = line.Trim();
        var following = next.Trim();
        if (current.Length == 0 || following.Length == 0)
            return false;

        if (current.IndexOfAny(CodeSigns.ToCharArray()) >= 0 || following.IndexOfAny(CodeSigns.ToCharArray()) >= 0)
            return false;

        if (ListMarker().IsMatch(following) || Label().IsMatch(following))
            return false;

        if (SentenceEnds.Contains(current.TrimEnd(ClosingMarks.ToCharArray()).LastOrDefault()))
            return false;

        var first = following[0];
        var last = current[^1];
        if (IsCjk(first) && IsCjk(last))
            return Columns(current) + Columns(first) >= FullLine * paragraphColumns;

        // The next word would still have fitted: the author ended the line on purpose.
        var nextWord = following.Split(' ', 2)[0];
        if (Columns(current) + 1 + Columns(nextWord) < FullLine * paragraphColumns)
            return false;

        if (IsCjk(first) || IsCjk(last))
            return true;

        if (current.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < MinWordsInProse)
            return false;

        // Entries of an unmarked list start with a capital or a number; the middle of a sentence rarely does.
        var continuesSentence = char.IsLetter(first) && !char.IsUpper(first);
        return continuesSentence || UnfinishedEnd().IsMatch(current);
    }

    private static void AppendJoined(StringBuilder result, string line, string next)
    {
        if (line.EndsWith('\u00AD'))
        {
            result.Append(line, 0, line.Length - 1);
            return;
        }

        if (line.Length > 1 && line[^1] == '-' && char.IsLetter(line[^2]) && char.IsLower(next[0]))
        {
            var word = line[(line.LastIndexOf(' ') + 1)..^1];
            var isCompound = word.Contains('-') || CompoundStarts.Contains(word);
            result.Append(line, 0, isCompound ? line.Length : line.Length - 1);
            return;
        }

        result.Append(line);
        if (!(IsCjk(line[^1]) && IsCjk(next[0])))
            result.Append(' ');
    }

    private static int Columns(string text) => text.Sum(Columns);

    private static int Columns(char c) =>
        c >= '\u1100' && (IsCjk(c) || c is >= '\uAC00' and <= '\uD7AF') ? 2 : 1;

    /// <summary>Scripts written without spaces between words, with their full-width punctuation.</summary>
    private static bool IsCjk(char c) =>
        c is >= '\u2E80' and <= '\u9FFF'
            or >= '\uF900' and <= '\uFAFF'
            or >= '\uFF00' and <= '\uFF60'
            && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.OtherNotAssigned;
}
