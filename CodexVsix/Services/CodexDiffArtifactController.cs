using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CodexVsix.Services;

// Used on the UI thread so document updates cannot race a tab close.
internal sealed class CodexDiffArtifactController
{
    private readonly Dictionary<(string Conversation, string Path), ICodexDiffWindow> _windows = new();
    private readonly Func<FileDiff, string, ICodexDiffWindow?> _openComparison;

    internal CodexDiffArtifactController(Func<FileDiff, string, ICodexDiffWindow?> openComparison)
    {
        _openComparison = openComparison;
    }

    internal void Show(string key, string? content, string workingDirectory)
    {
        var activate = true;
        foreach (var file in Parse(content))
        {
            var windowKey = (key, file.Path);
            if (!_windows.TryGetValue(windowKey, out var window) || !window.TryUpdate(file))
            {
                _windows.Remove(windowKey);
                window = _openComparison(file, workingDirectory);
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
            if (!entry.Value.TryUpdate(file ?? new FileDiff(entry.Key.Path, string.Empty, string.Empty, null))) _windows.Remove(entry.Key);
        }
    }

    internal static IEnumerable<FileDiff> Parse(string? content)
    {
        if (string.IsNullOrEmpty(content)) yield break;
        string? beforePath = null;
        string? path = null;
        string? afterPath = null;
        var before = new List<string>();
        var after = new List<string>();
        var hunks = new List<string>();
        var previousPrefix = '\0';
        var inHunk = false;
        foreach (var line in content!.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                if (path is not null && inHunk) yield return BuildFileDiff(path, beforePath == afterPath, before, after, hunks);
                before.Clear();
                after.Clear();
                hunks.Clear();
                path = beforePath = afterPath = null;
                inHunk = false;
                previousPrefix = '\0';
            }
            else if (line.StartsWith("@@ ", StringComparison.Ordinal))
            {
                inHunk = true;
                hunks.Add(line);
            }
            else if (!inHunk && line.StartsWith("--- ", StringComparison.Ordinal))
            {
                beforePath = ReadPath(line.Substring(4));
            }
            else if (!inHunk && line.StartsWith("+++ ", StringComparison.Ordinal))
            {
                afterPath = ReadPath(line.Substring(4));
                path = afterPath ?? beforePath;
            }
            else if (inHunk && line.Length > 0)
            {
                if (line[0] == '\\' && line == "\\ No newline at end of file")
                {
                    hunks.Add(line);
                    if ((previousPrefix == ' ' || previousPrefix == '-') && before.Count > 0) before[before.Count - 1] = before.Last().TrimEnd('\n');
                    if ((previousPrefix == ' ' || previousPrefix == '+') && after.Count > 0) after[after.Count - 1] = after.Last().TrimEnd('\n');
                    continue;
                }

                previousPrefix = line[0];
                if (previousPrefix == ' ' || previousPrefix == '-') before.Add(line.Substring(1) + "\n");
                if (previousPrefix == ' ' || previousPrefix == '+') after.Add(line.Substring(1) + "\n");
                if (previousPrefix == ' ' || previousPrefix == '-' || previousPrefix == '+') hunks.Add(line);
            }
        }

        if (path is not null && inHunk) yield return BuildFileDiff(path, beforePath == afterPath, before, after, hunks);
    }

    private static FileDiff BuildFileDiff(string path, bool samePath, List<string> before, List<string> after, List<string> hunks)
    {
        var oldText = string.Concat(before);
        var newText = string.Concat(after);
        // Only a modification with a plain, identical Git path can be reversed here.
        var invalidChars = Path.GetInvalidFileNameChars();
        var safePath = path.Split('/').All(segment => segment.Length != 0
            && !string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase)
            && !segment.EndsWith(".", StringComparison.Ordinal) && !segment.EndsWith(" ", StringComparison.Ordinal)
            && segment.IndexOfAny(invalidChars) < 0 && segment.IndexOfAny(new[] { '[', ']' }) < 0);
        var patch = samePath && safePath && oldText != newText
            ? $"--- a/{path}\t\n+++ b/{path}\t\n{string.Join("\n", hunks)}\n"
            : null;
        return new FileDiff(path, oldText, newText, patch);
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
        internal FileDiff(string path, string before, string after, string? reversePatch)
        {
            Path = path;
            Before = before;
            After = after;
            Patch = reversePatch;
        }

        internal string Path { get; }
        internal string Before { get; }
        internal string After { get; }
        internal string? Patch { get; }
        internal bool CanUndo => Patch is not null;
    }
}

internal interface ICodexDiffWindow
{
    bool TryUpdate(CodexDiffArtifactController.FileDiff file);
    void Show(bool activate);
}
