using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CodexVsix.Services;

internal sealed class CodexTextAttachment
{
    internal const int PreviewLimit = 128 * 1024;
    internal const int AttachmentLimit = 16 * 1024;

    private CodexTextAttachment(string name, string text, bool truncated)
    {
        Name = name;
        Text = text;
        Truncated = truncated;
    }

    internal string Name { get; }
    internal string Text { get; }
    internal bool Truncated { get; }

    internal static async Task<CodexTextAttachment> ReadAsync(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".txt" or ".log" or ".md" or ".json" or ".csv"))
            throw new InvalidDataException("Choose a TXT, LOG, MD, JSON or CSV file.");

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, useAsync: true);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        var buffer = new char[PreviewLimit + 1];
        var length = await reader.ReadBlockAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
        if (length == 0 || buffer.Take(length).Any(character => char.IsControl(character) && character != '\r' && character != '\n' && character != '\t'))
            throw new InvalidDataException("The selected file is empty or contains binary data.");
        var previewLength = Math.Min(PreviewLimit, length);
        if (char.IsHighSurrogate(buffer[previewLength - 1])) previewLength--;
        var text = new string(buffer, 0, previewLength).Replace("\r\n", "\n").Replace('\r', '\n');
        return new CodexTextAttachment(Path.GetFileName(path), text, length > PreviewLimit);
    }
}
