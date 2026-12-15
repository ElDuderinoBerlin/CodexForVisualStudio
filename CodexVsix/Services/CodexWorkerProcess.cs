using System.Diagnostics;
using System.IO;
using System.Text;

namespace CodexVsix.Services;

internal static class CodexWorkerProcess
{
    internal const string AppServerMode = "app-server";

    internal static ProcessStartInfo? CreateStartInfo(string workingDirectory, string arguments = "")
    {
        var directory = Path.GetDirectoryName(typeof(CodexWorkerProcess).Assembly.Location)!;
        var executable = Path.Combine(directory, "git-worker", "CodexGitWorker.exe");
        if (!File.Exists(executable)) return null;

        return new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
    }
}
