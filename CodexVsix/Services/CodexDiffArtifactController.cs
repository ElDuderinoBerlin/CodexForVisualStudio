using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CodexVsix.Services;

// Used on the UI thread so document updates cannot race a tab close.
internal sealed class CodexDiffArtifactController
{
    private readonly Dictionary<(string Conversation, string Path), ICodexDiffWindow> _windows = new();
    private readonly string _directory;
    private readonly Func<string, string, string, ICodexDiffWindow?> _openComparison;

    internal CodexDiffArtifactController(string directory,
        Func<string, string, string, ICodexDiffWindow?> openComparison)
    {
        _directory = directory;
        _openComparison = openComparison;
    }

    internal void Show(string key, string? content)
    {
        var activate = true;
        foreach (var file in Parse(content))
        {
            var windowKey = (key, file.Path);
            if (!_windows.TryGetValue(windowKey, out var window) || !window.TryUpdate(file.Before, file.After))
            {
                _windows.Remove(windowKey);
                var name = Guid.NewGuid().ToString("N");
                var extension = Regex.Match(file.Path, @"\.[a-zA-Z0-9]{1,16}$").Value;
                var before = Path.Combine(_directory, name + "-before" + extension);
                var after = Path.Combine(_directory, name + "-after" + extension);
                Directory.CreateDirectory(_directory);
                window = null;
                try
                {
                    File.WriteAllText(before, file.Before);
                    File.WriteAllText(after, file.After);
                    window = _openComparison(before, after, file.Path);
                }
                finally
                {
                    if (window is null)
                    {
                        File.Delete(before);
                        File.Delete(after);
                    }
                }

                if (window is null) continue;
                _windows[windowKey] = window;
            }

            window.Show(activate);
            activate = false;
        }
    }

    internal void UpdateIfOpen(string key, string? content)
    {
        if (content is null) return;
        var open = _windows.Where(entry => entry.Key.Conversation == key).ToArray();
        if (open.Length == 0) return;

        var files = new Dictionary<string, FileDiff>(StringComparer.Ordinal);
        foreach (var file in Parse(content)) files[file.Path] = file;
        foreach (var entry in open)
        {
            if (!files.TryGetValue(entry.Key.Path, out var file) && content.Length != 0) continue;
            if (!entry.Value.TryUpdate(file?.Before ?? string.Empty, file?.After ?? string.Empty)) _windows.Remove(entry.Key);
        }
    }

    internal static IEnumerable<FileDiff> Parse(string? content)
    {
        if (string.IsNullOrEmpty(content)) yield break;
        string? beforePath = null;
        string? path = null;
        var before = new List<string>();
        var after = new List<string>();
        var previousPrefix = '\0';
        var inHunk = false;
        foreach (var line in content!.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                if (path is not null && inHunk) yield return new FileDiff(path, before, after);
                before.Clear();
                after.Clear();
                path = beforePath = null;
                inHunk = false;
                previousPrefix = '\0';
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                inHunk = true;
            }
            else if (!inHunk && line.StartsWith("--- ", StringComparison.Ordinal))
            {
                beforePath = ReadPath(line.Substring(4));
            }
            else if (!inHunk && line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                path = ReadPath(line.Substring(4)) ?? beforePath;
            }
            else if (inHunk && line.Length > 0)
            {
                if (line[0] == '\\' && line == "\\ No newline at end of file")
                {
                    if ((previousPrefix == ' ' || previousPrefix == '-') && before.Count > 0) before[before.Count - 1] = before.Last().TrimEnd('\n');
                    if ((previousPrefix == ' ' || previousPrefix == '+') && after.Count > 0) after[after.Count - 1] = after.Last().TrimEnd('\n');
                    continue;
                }

                previousPrefix = line[0];
                if (previousPrefix == ' ' || previousPrefix == '-') before.Add(line.Substring(1) + "\n");
                if (previousPrefix == ' ' || previousPrefix == '+') after.Add(line.Substring(1) + "\n");
            }
        }

        if (path is not null && inHunk) yield return new FileDiff(path, before, after);
    }

    private static string? ReadPath(string header)
    {
        var path = header.Split('\t')[0].Trim('"');
        if (path == "/dev/null") return null;
        return path.StartsWith("a/", StringComparison.Ordinal) || path.StartsWith("b/", StringComparison.Ordinal)
            ? path.Substring(2) : path;
    }

    internal sealed class FileDiff
    {
        internal FileDiff(string path, List<string> before, List<string> after)
        {
            Path = path;
            Before = string.Concat(before);
            After = string.Concat(after);
        }

        internal string Path { get; }
        internal string Before { get; }
        internal string After { get; }
    }
}

internal interface ICodexDiffWindow
{
    bool TryUpdate(string before, string after);
    void Show(bool activate);
}
