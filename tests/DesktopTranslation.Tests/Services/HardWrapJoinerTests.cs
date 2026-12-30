using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class HardWrapJoinerTests
{
    [Fact]
    public void SentencesFromAPdf_AreJoined_AndParagraphsStayApart()
    {
        const string text =
            "The Transformer allows for significantly more parallelization and can\n" +
            "reach a new state of the art in translation quality after being trained\n" +
            "for as little as twelve hours on eight GPUs.\n" +
            "\n" +
            "In this section we describe the model.";

        Assert.Equal(
            "The Transformer allows for significantly more parallelization and can reach a new state of the art " +
            "in translation quality after being trained for as little as twelve hours on eight GPUs.\n\n" +
            "In this section we describe the model.",
            HardWrapJoiner.Join(text));
    }

    [Fact]
    public void WordDividedAtTheLineEnd_IsPutBackTogether()
    {
        const string text =
            "We propose a new simple network archi-\n" +
            "tecture based solely on attention, with a self-\n" +
            "attention layer in every block of the model.";

        Assert.Equal(
            "We propose a new simple network architecture based solely on attention, with a self-attention layer " +
            "in every block of the model.",
            HardWrapJoiner.Join(text));
    }

    [Fact]
    public void ChineseLines_AreJoinedWithoutASpace()
    {
        const string text =
            "本研究提出一種新的方法來處理長文本翻譯中的斷行問題並且在多\n" +
            "個資料集上驗證了它的效果。";

        Assert.Equal(
            "本研究提出一種新的方法來處理長文本翻譯中的斷行問題並且在多個資料集上驗證了它的效果。",
            HardWrapJoiner.Join(text));
    }

    [Theory]
    [InlineData("- Install the latest version of the application first\n- Restart your computer when the setup is finished\n- Open the settings page")]
    [InlineData("File\nEdit\nView\nHelp")]
    [InlineData("var total = items.Where(i => i.IsActive).Sum(i => i.Price);\nreturn total * (1 + taxRate) - discount.GetValueOrDefault();")]
    [InlineData("Name: The quick brown fox jumps over the lazy dog\nDate: The thirtieth of December in the evening\nPlace: somewhere")]
    [InlineData("This is a complete sentence that ends with a full stop.\nand this line starts in lower case but it is a new one.")]
    [InlineData("Roses are red,\nviolets are blue,\nsugar is sweet")]
    public void LineBreaksTheAuthorMeant_AreKept(string text)
    {
        Assert.Equal(text, HardWrapJoiner.Join(text));
    }
}
