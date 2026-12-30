using DesktopTranslation.Services;

namespace DesktopTranslation.Tests.Services;

public class TextChunkerTests
{
    [Fact]
    public void Pieces_FitTheLimit_AndAddUpToTheOriginal()
    {
        var text = string.Join("\n\n", Enumerable.Range(0, 40).Select(i =>
            $"Paragraph {i} has a sentence. It has another one, with a comma! " + new string('長', i) + "。" + new string('x', i * 3)));

        var pieces = TextChunker.Split(text, 100);

        Assert.All(pieces, piece => Assert.InRange(piece.Text.Length, 1, 100));
        Assert.Equal(text, string.Concat(pieces.Select(piece => piece.Text + piece.Separator)));
    }

    [Fact]
    public void Cut_FallsBetweenSentences()
    {
        var pieces = TextChunker.Split("This is the first sentence. This is the second sentence.", 40);

        Assert.Equal(new[] { "This is the first sentence.", "This is the second sentence." }, pieces.Select(p => p.Text));
    }

    [Fact]
    public void DecimalPoint_IsNotASentenceEnd()
    {
        var pieces = TextChunker.Split("the price went up to 3.14159265358979 dollars", 25);

        Assert.DoesNotContain(pieces, piece => piece.Text.EndsWith("3."));
    }

    [Fact]
    public void Emoji_IsNeverCutInHalf()
    {
        var pieces = TextChunker.Split(string.Concat(Enumerable.Repeat("😀", 30)), 7);

        Assert.All(pieces, piece => Assert.Equal(0, piece.Text.Length % 2));
    }
}
