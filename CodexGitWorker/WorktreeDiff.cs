using System.Diagnostics;
using System.Text;

namespace CodexGitWorker;

internal sealed class WorktreeDiff(string root) : IDisposable
{
    private const int MaxOutputCharacters = 4 * 1024 * 1024;
    private readonly string _scratch = Path.Combine(Path.GetTempPath(), "CodexVsix-turn-" + Guid.NewGuid().ToString("N"));
    private Dictionary<string, string>? _environment;
    private string? _head;
    private string? _before;

    internal async Task<bool> CaptureAsync(CancellationToken cancellationToken)
    {
        var objectDirectory = (await RunGitAsync(["rev-parse", "--path-format=absolute", "--git-path", "objects"], cancellationToken))?.Trim();
        if (objectDirectory is null || !Directory.Exists(objectDirectory)) return false;

        var temporaryObjects = Path.Combine(_scratch, "objects");
        _environment = new Dictionary<string, string>
        {
            ["GIT_INDEX_FILE"] = Path.Combine(_scratch, "index"),
            ["GIT_OBJECT_DIRECTORY"] = temporaryObjects,
            // Git accepts C-style quoted entries in its path list.
            ["GIT_ALTERNATE_OBJECT_DIRECTORIES"] = '"' + objectDirectory.Replace('\\', '/') + '"'
        };

        _head = await ReadHeadAsync(cancellationToken);
        _before = await CaptureTreeAsync(cancellationToken);
        return _before is not null;
    }

    internal async Task<string?> CompareAsync(CancellationToken cancellationToken)
    {
        if (_before is null || _head != await ReadHeadAsync(cancellationToken)) return null;
        var after = await CaptureTreeAsync(cancellationToken);
        if (after is null || after == _before || _head != await ReadHeadAsync(cancellationToken)) return null;

        return await RunGitAsync(["-c", "core.quotepath=false", "-c", "core.bigFileThreshold=2m", "diff",
            "--patch", "--no-color", "--no-ext-diff", "--no-textconv", "--no-renames", "--src-prefix=a/", "--dst-prefix=b/",
            _before, after, "--"], cancellationToken, isolated: true);
    }

    private async Task<string?> ReadHeadAsync(CancellationToken cancellationToken) =>
        (await RunGitAsync(["rev-parse", "--verify", "HEAD"], cancellationToken))?.Trim();

    private async Task<string?> CaptureTreeAsync(CancellationToken cancellationToken)
    {
        var status = await RunGitAsync(["status", "--porcelain=v1", "-z", "--untracked-files=normal", "--ignore-submodules=all"], cancellationToken);
        if (status is null) return null;
        if (status.Length == 0 && _head is not null) return _head;

        // The temporary index and object directory are independent of the user's staging area.
        Directory.CreateDirectory(_environment!["GIT_OBJECT_DIRECTORY"]);
        if (await RunGitAsync(["read-tree", _head ?? "--empty"], cancellationToken, isolated: true) is null) return null;
        if (await RunGitAsync(["add", "--all", "--", "."], cancellationToken, isolated: true) is null) return null;
        return (await RunGitAsync(["write-tree"], cancellationToken, isolated: true))?.Trim();
    }

    private async Task<string?> RunGitAsync(string[] arguments, CancellationToken cancellationToken, bool isolated = false)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var argument in new[] { "--no-optional-locks", "-c", "core.fsmonitor=false", "-c", "core.splitIndex=false" }.Concat(arguments))
            startInfo.ArgumentList.Add(argument);
        if (isolated)
        {
            foreach (var variable in _environment!) startInfo.Environment[variable.Key] = variable.Value;
        }

        using var process = Process.Start(startInfo);
        if (process is null) return null;
        using var terminate = cancellationToken.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        var output = ReadBoundedAsync(process.StandardOutput, cancellationToken);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, cancellationToken);
        await Task.WhenAll(output, errors, process.WaitForExitAsync(cancellationToken));
        return process.ExitCode == 0 ? await output : null;
    }

    private static async Task<string?> ReadBoundedAsync(StreamReader stream, CancellationToken cancellationToken)
    {
        var buffer = new char[8192];
        var result = new StringBuilder();
        var truncated = false;
        int length;
        while ((length = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (result.Length + length > MaxOutputCharacters) truncated = true;
            if (!truncated) result.Append(buffer, 0, length);
        }
        return truncated ? null : result.ToString();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_scratch)) Directory.Delete(_scratch, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
