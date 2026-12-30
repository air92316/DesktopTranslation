using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class LanguageDetectorTests
{
    [Theory]
    [InlineData("Hello world", "zh-TW")]
    [InlineData("This is a test", "zh-TW")]
    [InlineData("Bonjour le monde", "zh-TW")]
    [InlineData("これはテストです", "zh-TW")]  // Japanese -> still targets zh-TW
    public void Detect_NonChinese_ReturnsZhTW(string input, string expected)
    {
        Assert.Equal(expected, LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("你好世界", "en")]
    [InlineData("這是一個測試文字", "en")]
    [InlineData("今天天氣很好，我想出去走走", "en")]
    public void Detect_Chinese_ReturnsEn(string input, string expected)
    {
        Assert.Equal(expected, LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("Hello 你好 world", "zh-TW")]  // Mixed, CJK < 30%
    [InlineData("這是test測試", "en")]           // Mixed, CJK > 30%
    public void Detect_Mixed_UsesThreshold(string input, string expected)
    {
        Assert.Equal(expected, LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Detect_EmptyOrWhitespace_DefaultsToZhTW(string input)
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Fact]
    public void Detect_OnlyPunctuation_DefaultsToZhTW()
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("...!!!???")));
    }

    [Fact]
    public void Detect_SingleCjkCharacter_ReturnsEn()
    {
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("中")));
    }

    [Fact]
    public void Detect_SingleLatinCharacter_ReturnsZhTW()
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("A")));
    }

    [Fact]
    public void Detect_CjkExtensionA_ReturnsEn()
    {
        // \u3400 is first char in CJK Extension A
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("\u3400\u3401\u3402")));
    }

    [Fact]
    public void Detect_OnlyDigits_DefaultsToZhTW()
    {
        // Digits are not CJK and not whitespace/punctuation, so they count as non-CJK chars
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("12345")));
    }

    [Theory]
    [InlineData("@#$%^&*")]
    [InlineData("+-=<>")]
    public void Detect_SymbolsOnly_DefaultsToZhTW(string input)
    {
        // Symbols that are classified as punctuation are skipped, leaving totalChars == 0
        // Symbols not classified as punctuation count as non-CJK
        var result = LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input));
        Assert.Equal("zh-TW", result);
    }

    [Fact]
    public void Detect_Emoji_DefaultsToZhTW()
    {
        // Emoji are outside CJK ranges and not punctuation/whitespace
        // They count as non-CJK characters
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("\uD83D\uDE00\uD83D\uDE01")));
    }

    [Fact]
    public void Detect_CjkCompatibility_ReturnsEn()
    {
        // \uF900 is first char in CJK Compatibility Ideographs
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("\uF900\uF901\uF902")));
    }

    [Fact]
    public void Detect_DigitsDoNotOutweighChinese()
    {
        // Numbers carry no language: "123中" is Chinese text with a number in it.
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("123\u4E2D")));
    }

    [Fact]
    public void Detect_JustAboveThreshold_ReturnsEn()
    {
        // 4 CJK out of 10 total = 0.40 > 0.30 => en
        // "abcdef中中中中" => 6 non-CJK + 4 CJK = 10, ratio = 0.40
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("abcdef\u4E2D\u4E2D\u4E2D\u4E2D")));
    }

    [Fact]
    public void Detect_Null_DefaultsToZhTW()
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(null!)));
    }

    [Fact]
    public void Detect_TabsAndNewlines_DefaultsToZhTW()
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("\t\n\r")));
    }

    [Theory]
    [InlineData("東京都内で新型車両の運行開始")]
    [InlineData("会議の資料を確認してください")]
    [InlineData("首相、訪米中止を決定")]
    [InlineData("駅前広場")]                       // no kana, but 駅 and 広 only exist in Japanese
    [InlineData("給付金の申請方法")]               // hardly any kana, and characters that look Chinese at first
    [InlineData("那覇空港の混雑状況")]
    [InlineData("領土返還の交渉経過")]
    [InlineData("新日鐵住金の決算")]
    public void Japanese_WithManyKanji_IsTranslatedToChinese(string input)
    {
        Assert.Equal("ja", LanguageDetector.Detect(input).Code);
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("使用 React 18 的 useState Hook 來管理 component 的 local state")]
    [InlineData("請先安裝 Node.js 再執行 npm install")]
    [InlineData("Claude Code 的 hooks 設定")]
    [InlineData("詳見 https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc 的說明")]
    [InlineData("我們在東京駅集合，然後去吃拉麵")]   // one Japanese word inside a Chinese sentence
    [InlineData("這間鮮の味很好吃")]
    [InlineData("塩酥雞")]                         // Taiwanese shops like to write 塩, 鉄, 円 and の
    [InlineData("鹿の角咖啡廳")]
    [InlineData("售價 3000 円")]
    [InlineData("Google Chrome 下載")]
    [InlineData("npm install 教學")]
    public void Chinese_MixedWithForeignTerms_IsStillChinese(string input)
    {
        Assert.Equal("zh-TW", LanguageDetector.Detect(input).Code);
        Assert.Equal("en", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("The word 你好 means hello in Chinese")]
    [InlineData("Click 設定 to open the settings window")]
    [InlineData("The particle 的 is used to mark possession")]
    public void English_QuotingChinese_IsStillEnglish(string input)
    {
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect(input)));
    }

    [Theory]
    [InlineData("简体中文说明文档", "zh-CN", true)]
    [InlineData("繁體中文說明文件", "zh-TW", true)]
    [InlineData("안녕하세요", "ko", true)]
    [InlineData("สวัสดีครับ", "th", true)]
    [InlineData("Tiếng Việt rất đẹp", "vi", true)]
    [InlineData("Привет мир", "ru", false)]          // could also be another Cyrillic language
    [InlineData("Good morning", "en", false)]        // could also be another Latin language
    [InlineData("Où est la gare", "unknown", false)] // accents: not English, let the service say which
    [InlineData("Il a été très gentil", "unknown", false)]
    [InlineData("Das Mädchen ist in der Schule", "unknown", false)]
    [InlineData("I went to a café with my friends", "en", false)] // one borrowed word
    [InlineData("12345 !!!", "unknown", false)]
    public void Detect_ReportsLanguageAndWhetherTheScriptProvesIt(string input, string code, bool certain)
    {
        Assert.Equal(new DetectedLanguage(code, certain), LanguageDetector.Detect(input));
    }

    [Fact]
    public void ChineseText_UsesTheTargetTheUserChoseLast()
    {
        Assert.Equal("ja", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("你好世界"), chineseTarget: "ja"));
        Assert.Equal("zh-TW", LanguageDetector.GetTargetLanguage(LanguageDetector.Detect("Hello world"), chineseTarget: "ja"));
    }
}
