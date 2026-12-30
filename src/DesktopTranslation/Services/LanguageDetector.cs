using System.Text.RegularExpressions;
using DesktopTranslation.Helpers;

namespace DesktopTranslation.Services;

/// <param name="IsCertain">
/// True when the script itself proves the language. False for a guess such as "en" for plain Latin letters,
/// where a language reported by the translation service is more trustworthy.
/// </param>
public readonly record struct DetectedLanguage(string Code, bool IsCertain);

/// <summary>Decides, without any network call, what language a text is in and which way to translate it.</summary>
public static partial class LanguageDetector
{
    /// <summary>Stands for "find out yourself" where a source language is expected.</summary>
    public const string Auto = "auto";
    public const string UnknownCode = "unknown";
    private const string TraditionalChinese = "zh-TW";
    private const string SimplifiedChinese = "zh-CN";

    /// <summary>A Latin word says about as much as two Han characters, so "Node.js" does not outweigh a Chinese sentence.</summary>
    private const double LatinWordWeight = 2;
    private const double OtherLetterWeight = 0.5;

    private const double MostlyChinese = 0.4;
    /// <summary>Below this share the Chinese characters are only quoted inside a foreign text.</summary>
    private const double PartlyChinese = 0.15;
    private const double DominantScript = 0.3;
    /// <summary>A Chinese sentence that merely mentions a Japanese word stays below this share of kana.</summary>
    private const double QuotedKana = 0.2;

    /// <summary>Simplified forms that exist only in Japanese: Chinese uses a different character for each.</summary>
    private const string JapaneseOnlyKanji =
        "発駅円気図団対応広楽売読歩毎挙験検権観関帰済剤価仏払沢択釈拝桜栄営戦単弾総聴庁鉄転県両満黒塩竜滝駆獣穂雑蔵臓様変込働峠畑匂";

    /// <summary>
    /// Characters that Japanese does not use; they tell a Chinese text with a の or 駅 in it from Japanese.
    /// Look out: 給, 把, 那, 没, 什, 還 and 吃 are common in Japanese (給付金, 那覇, 返還), and old forms like 鐵 live on in names.
    /// </summary>
    private const string ChineseOnlyCharacters = "你她它這們嗎吧呢啊很沒說讓麼怎哪啦喔雞燒廳價灣咖啡烤滷奶这们吗还说让给么";

    /// <summary>Words that hold a Chinese sentence together. No 你, or a quoted 你好 would turn English text into Chinese.</summary>
    private const string ChineseGrammarWords = "的了是在和及或來把被請會也就都不為於到用將以並可這那們嗎吧呢很沒還說讓給什麼怎哪跟这们吗没还说让给么来请会为于将并";

    [GeneratedRegex(@"\b(the|an?|is|are|was|were|of|to|in|and|for|with|that|this|on|it|you|as|by|from|or)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EnglishGrammarWords();

    /// <summary>Unlike "in", "a" or "is", these are no words of any other European language.</summary>
    [GeneratedRegex(@"\b(the|and|with|that|this|you|from|were|they|which|your|their|would)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnmistakablyEnglish();

    public static bool IsChinese(string code) => code.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Foreign text goes to Traditional Chinese, Chinese text goes to <paramref name="chineseTarget"/>.
    /// </summary>
    public static string GetTargetLanguage(DetectedLanguage source, string chineseTarget = "en") =>
        IsChinese(source.Code) ? chineseTarget : TraditionalChinese;

    public static DetectedLanguage Detect(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new DetectedLanguage(UnknownCode, false);

        double han = 0, kana = 0, hangul = 0, latin = 0, arabic = 0, thai = 0, cyrillic = 0, devanagari = 0, other = 0;
        bool japaneseKana = false, japaneseKanji = false, possessiveNo = false;
        bool chineseOnly = false, chineseGrammar = false, vietnamese = false, accented = false;
        bool insideLatinWord = false, endsInChinese = false;

        foreach (var c in text)
        {
            if (char.IsLetter(c))
                endsInChinese = IsHan(c);

            if (IsLatin(c))
            {
                if (!insideLatinWord)
                    latin += LatinWordWeight;
                insideLatinWord = true;
                accented |= c > '\u007F';
                vietnamese |= IsVietnamese(c);
                continue;
            }

            // "Node.js", "user_id" and URLs are one word each: ASCII signs and digits don't end it.
            if (char.IsWhiteSpace(c) || c > '\u007F')
                insideLatinWord = false;

            if (IsHan(c))
            {
                han++;
                japaneseKanji |= JapaneseOnlyKanji.Contains(c);
                chineseOnly |= ChineseOnlyCharacters.Contains(c);
                chineseGrammar |= ChineseGrammarWords.Contains(c);
            }
            else if (IsKana(c))
            {
                kana++;
                possessiveNo |= c == 'の';              // common in Chinese shop names as well
                japaneseKana |= c is not ('の' or 'ー');
            }
            else if (IsHangul(c)) hangul++;
            else if (c is >= '\u0600' and <= '\u06FF' or >= '\u0750' and <= '\u077F') arabic += OtherLetterWeight;
            else if (c is >= '\u0E00' and <= '\u0E7F') thai += OtherLetterWeight;
            else if (c is >= '\u0400' and <= '\u04FF') cyrillic += OtherLetterWeight;
            else if (c is >= '\u0900' and <= '\u097F') devanagari += OtherLetterWeight;
            else if (char.IsLetter(c)) other += OtherLetterWeight;
            // Digits, punctuation, symbols and emoji carry no language.
        }

        var total = han + kana + hangul + latin + arabic + thai + cyrillic + devanagari + other;
        if (total == 0)
            return new DetectedLanguage(UnknownCode, false);

        var onlyQuotesJapanese = chineseOnly && kana / (han + kana) < QuotedKana;
        var looksJapanese = japaneseKana || japaneseKanji || possessiveNo;
        if (looksJapanese && !onlyQuotesJapanese && (han + kana) / total > DominantScript)
            return new DetectedLanguage("ja", true);

        if (hangul / total > DominantScript)
            return new DetectedLanguage("ko", true);

        // "Google Chrome 下載" is Chinese as well: the noun that everything else describes comes last.
        var chineseShare = han / total;
        if (chineseShare > MostlyChinese
            || (chineseShare > PartlyChinese && (chineseGrammar || endsInChinese) && !EnglishGrammarWords().IsMatch(text)))
        {
            return new DetectedLanguage(IsSimplified(text) ? SimplifiedChinese : TraditionalChinese, true);
        }

        if (thai / total > DominantScript)
            return new DetectedLanguage("th", true);
        if (arabic / total > DominantScript)
            return new DetectedLanguage("ar", false);
        if (cyrillic / total > DominantScript)
            return new DetectedLanguage("ru", false);
        if (devanagari / total > DominantScript)
            return new DetectedLanguage("hi", false);

        if (vietnamese)
            return new DetectedLanguage("vi", true);
        if (latin / total > 0.5 && (!accented || UnmistakablyEnglish().IsMatch(text))) // "with my friends at a café"
            return new DetectedLanguage("en", false);

        return new DetectedLanguage(UnknownCode, false);
    }

    /// <summary>Simplified when more characters change on the way to Traditional than on the way to Simplified.</summary>
    private static bool IsSimplified(string text) =>
        CountChanges(text, Win32Interop.LCMAP_TRADITIONAL_CHINESE) > CountChanges(text, Win32Interop.LCMAP_SIMPLIFIED_CHINESE);

    private static int CountChanges(string text, uint mapping)
    {
        var mapped = new char[text.Length];
        var length = Win32Interop.LCMapStringEx(
            SimplifiedChinese, mapping, text, text.Length, mapped, mapped.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        var changes = 0;
        for (var i = 0; i < Math.Min(length, text.Length); i++)
        {
            if (mapped[i] != text[i])
                changes++;
        }
        return changes;
    }

    private static bool IsHan(char c) =>
        c is >= '\u4E00' and <= '\u9FFF'      // CJK Unified Ideographs
            or >= '\u3400' and <= '\u4DBF'    // Extension A
            or >= '\uF900' and <= '\uFAFF'    // Compatibility Ideographs
            or >= '\u3100' and <= '\u312F';   // Bopomofo

    private static bool IsKana(char c) =>
        c is >= '\u3041' and <= '\u30FE' and not '・'
            or >= '\uFF66' and <= '\uFF9D';   // half-width katakana

    private static bool IsHangul(char c) =>
        c is >= '\uAC00' and <= '\uD7AF'
            or >= '\u1100' and <= '\u11FF'
            or >= '\u3130' and <= '\u318F';

    private static bool IsLatin(char c) =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'
            or >= '\u00C0' and <= '\u024F' and not '×' and not '÷'
            or >= '\u1E00' and <= '\u1EFF';

    private static bool IsVietnamese(char c) =>
        c is >= '\u1EA0' and <= '\u1EF9' or 'đ' or 'Đ' or 'ơ' or 'Ơ' or 'ư' or 'Ư';
}
