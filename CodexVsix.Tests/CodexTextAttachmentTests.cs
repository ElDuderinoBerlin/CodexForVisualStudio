using System.IO;
using System.Text;
using System.Threading.Tasks;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexTextAttachmentTests
{
    [Theory]
    [InlineData("build.log")]
    [InlineData("data.csv")]
    [InlineData("settings.json")]
    [InlineData("notes.md")]
    public async Task ReadsUnicodeTextAndPreservesIndentation(string name)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, name);
        File.WriteAllText(path, "  Grüße\r\n\tvalue\r\n", Encoding.Unicode);
        var attachment = await CodexTextAttachment.ReadAsync(path);
        Assert.Equal(name, attachment.Name);
        Assert.Equal("  Grüße\n\tvalue\n", attachment.Text);
        Assert.False(attachment.Truncated);
    }

    [Fact]
    public async Task LimitsLargePreviewsWithoutSplittingAUnicodeCharacter()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "large.log");
        var prefix = new string('a', CodexTextAttachment.PreviewLimit - 1);
        File.WriteAllText(path, prefix + "😀 suffix", new UTF8Encoding(false));
        var attachment = await CodexTextAttachment.ReadAsync(path);
        Assert.True(attachment.Truncated);
        Assert.Equal(prefix, attachment.Text);
    }

    [Fact]
    public async Task RejectsBinaryTextFiles()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "binary.txt");
        File.WriteAllBytes(path, new byte[] { 0x61, 0x00, 0x62 });
        await Assert.ThrowsAsync<InvalidDataException>(() => CodexTextAttachment.ReadAsync(path));
    }
}
