using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using CodexVsix.Models;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexProcessServiceProtocolTests
{
    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The simulated server uses asynchronous continuations.")]
    public async Task InterruptWaitsForTurnCompletionAfterServerAcceptsIt()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var interrupt = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellation = CodexProcessService.InterruptTurnAndWaitAsync(_ => interrupt.Task,
            completion.Task, TimeSpan.FromSeconds(5), CancellationToken.None);
        interrupt.SetResult(true);
        Assert.False(cancellation.IsCompleted);
        completion.SetResult(true);
        Assert.True(await cancellation);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("unanswered")]
    [InlineData("turn-still-running")]
    public async Task UnconfirmedInterruptRequiresFallback(string response)
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task SendAsync(CancellationToken _) => response switch
        {
            "rejected" => Task.FromException(new InvalidOperationException("rejected")),
            "unanswered" => pending.Task,
            _ => Task.CompletedTask
        };

        Assert.False(await CodexProcessService.InterruptTurnAndWaitAsync(SendAsync, pending.Task,
            TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }

    [Fact]
    public async Task DisposedServiceRejectsNewExecutionBeforeResolvingTheCli()
    {
        using var service = new CodexProcessService();
        service.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ExecuteAsync("prompt",
            new CodexExtensionSettings(), Array.Empty<string>(), "", _ => { }, _ => { }, null, null,
            CancellationToken.None));
    }

    [Fact]
    [SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "Both execution tasks are started in this test and canceled by disposal.")]
    public async Task DisposeCancelsInitializationAndAnExecutionWaitingForItsGate()
    {
        using var temp = new TemporaryDirectory();
        using var service = new CodexProcessService();
        var initializing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.MissingExecutableHandler = async (_, _, token) =>
        {
            initializing.SetResult(true);
            await Task.Delay(Timeout.Infinite, token);
            return false;
        };
        var settings = new CodexExtensionSettings
        {
            CodexExecutablePath = System.IO.Path.Combine(temp.Path, "missing-codex.exe"),
            WorkingDirectory = temp.Path
        };
        Task<int> ExecuteAsync() => service.ExecuteAsync("prompt", settings, Array.Empty<string>(), "",
            _ => { }, _ => { }, null, null, CancellationToken.None);
        var first = ExecuteAsync();
        Assert.Same(initializing.Task, await Task.WhenAny(initializing.Task, Task.Delay(5000)));
        var waiting = ExecuteAsync();
        service.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public void ScalarAppServerErrorDoesNotAttemptChildAccess()
    {
        var error = new JValue("company gateway rejected the request");

        var message = CodexProcessService.ExtractAppServerErrorMessage(error, "fallback");
        var code = CodexProcessService.ExtractAppServerErrorCode(error);

        Assert.Equal("company gateway rejected the request", message);
        Assert.Null(code);
    }

    [Fact]
    public void ObjectAppServerErrorPreservesMessageAndNumericStringCode()
    {
        var error = new JObject
        {
            ["message"] = "invalid provider response",
            ["code"] = "-32602"
        };

        var message = CodexProcessService.ExtractAppServerErrorMessage(error, "fallback");
        var code = CodexProcessService.ExtractAppServerErrorCode(error);

        Assert.Equal("invalid provider response", message);
        Assert.Equal(-32602, code);
    }

    [Fact]
    public void StructuredAppServerErrorCodeIsIgnoredInsteadOfThrowing()
    {
        var error = new JObject
        {
            ["message"] = "malformed code",
            ["code"] = new JObject { ["unexpected"] = true }
        };

        Assert.Null(CodexProcessService.ExtractAppServerErrorCode(error));
    }
}
