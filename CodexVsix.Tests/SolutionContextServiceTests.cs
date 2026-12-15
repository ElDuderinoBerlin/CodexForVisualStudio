using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class SolutionContextServiceTests
{
    [Fact]
    public void FormatPathRequiresARealDirectoryBoundary()
    {
        using var temp = new TemporaryDirectory();
        var root = Path.Combine(temp.Path, "foo");
        var inside = Path.Combine(root, "src", "file.cs");
        var sibling = Path.Combine(temp.Path, "foobar", "file.cs");
        var service = new SolutionContextService();

        Assert.Equal("src/file.cs", service.FormatPathForPrompt(root, inside));
        Assert.Equal(Path.GetFullPath(sibling).Replace('\\', '/'), service.FormatPathForPrompt(root, sibling));
    }

    [Fact]
    public void FormatPathPreservesDriveRootContainment()
    {
        using var temp = new TemporaryDirectory();
        var root = Path.GetPathRoot(temp.Path)!;
        var service = new SolutionContextService();

        var result = service.FormatPathForPrompt(root, temp.Path);

        Assert.False(Path.IsPathRooted(result));
        Assert.DoesNotContain(":", result);
    }

    [Fact]
    public async Task FileIndexPrunesGeneratedDirectoriesAndSupportsSpaces()
    {
        using var temp = new TemporaryDirectory();
        WriteFile(Path.Combine(temp.Path, "src", "Feature Folder", "Good File.cs"));
        WriteFile(Path.Combine(temp.Path, "bin", "Ignored.cs"));
        WriteFile(Path.Combine(temp.Path, "node_modules", "IgnoredToo.js"));
        var service = new SolutionContextService();

        var results = await service.FindSolutionFilesAsync(temp.Path, "Good File", CancellationToken.None);

        Assert.Single(results);
        Assert.Equal("src/Feature Folder/Good File.cs", results.Single());
        Assert.DoesNotContain(results, path => path.IndexOf("Ignored", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    [Fact]
    public async Task OverlappingSearchesNeverReuseAnIndexFromAnotherFolder()
    {
        using var firstRoot = new TemporaryDirectory();
        using var secondRoot = new TemporaryDirectory();
        using var finishSecondBuild = new ManualResetEventSlim();
        var service = new SolutionContextService(root =>
        {
            if (root == firstRoot.Path) return new[] { "first.cs" };
            if (!finishSecondBuild.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new[] { "second.cs" };
        });
        Assert.Equal("first.cs", Assert.Single(await service.FindSolutionFilesAsync(firstRoot.Path, "", CancellationToken.None)));
        var firstSearch = service.FindSolutionFilesAsync(secondRoot.Path, "", CancellationToken.None);
        var secondSearch = service.FindSolutionFilesAsync(secondRoot.Path, "", CancellationToken.None);
        finishSecondBuild.Set();
        Assert.Equal("second.cs", Assert.Single(await firstSearch));
        Assert.Equal("second.cs", Assert.Single(await secondSearch));
    }

    [Theory]
    [InlineData("")]
    [InlineData("item")]
    public async Task FileSearchReturnsTheSameTopThirtyForOneHundredThousandFiles(string query)
    {
        using var root = new TemporaryDirectory();
        var files = new[] { "item.cs", "ITEM.cs" }
            .Concat(Enumerable.Range(0, 99998).Reverse().Select(index => $"src/{index % 10}/item-{index:D5}.cs"))
            .ToArray();
        var service = new SolutionContextService(_ => files);
        var expected = files.OrderBy(path => query.Length == 0 ? 0 : path.IndexOf(query, StringComparison.OrdinalIgnoreCase) * 10 + path.Length)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase).Take(30);

        Assert.Equal(expected, await service.FindSolutionFilesAsync(root.Path, query, CancellationToken.None));
    }

    [Fact]
    public void RankingStopsWhenTheQueryIsCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => SolutionContextService.RankFileSuggestions(Files(), "item", cancellation.Token));

        IEnumerable<string> Files()
        {
            yield return "item.cs";
            cancellation.Cancel();
            yield return "item2.cs";
            throw new InvalidOperationException("The canceled query kept scanning.");
        }
    }

    private static void WriteFile(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "test");
    }
}
