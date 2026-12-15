using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace CodexVsix.Services;

[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The worker exchanges data through redirected process streams.")]
internal sealed class CodexGitWorkerClient : IDisposable
{
    private readonly Process _worker;

    private CodexGitWorkerClient(Process worker) => _worker = worker;

    internal static async Task<CodexGitWorkerClient?> StartAsync(string root, CancellationToken cancellationToken)
    {
        var startInfo = CodexWorkerProcess.CreateStartInfo(root);
        if (startInfo is null) return null;

        CodexGitWorkerClient? client = null;
        var ready = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var process = Process.Start(startInfo);
            if (process is null) return null;
            client = new CodexGitWorkerClient(process);
            ready = await client.ReadAsync(cancellationToken).ConfigureAwait(false) == "ready";
            return ready ? client : null;
        }
        catch (Win32Exception) { return null; }
        finally
        {
            if (!ready) client?.Dispose();
        }
    }

    internal async Task<string?> CompareAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _worker.StandardInput.WriteLineAsync("compare").ConfigureAwait(false);
        var reply = await ReadAsync(cancellationToken).ConfigureAwait(false);
        return reply is null ? null : JsonConvert.DeserializeObject<string>(reply);
    }

    private async Task<string?> ReadAsync(CancellationToken cancellationToken)
    {
        var read = _worker.StandardOutput.ReadLineAsync();
        var exit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => exit.TrySetResult(true)))
        {
            await Task.WhenAny(read, exit.Task).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return await read.ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        // Closing stdin also releases a worker that is waiting for the compare command.
        try { _worker.StandardInput.Close(); }
        catch (IOException) { }
        _worker.Dispose();
    }
}
