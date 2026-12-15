using System;
using System.Collections.Generic;
using System.IO;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexDiffArtifactControllerTests
{
    private static string Patch(string file, string before, string after) =>
        $"diff --git a/{file} b/{file}\n--- a/{file}\n+++ b/{file}\n@@ -1,2 +1,2 @@\n context\n-{before}\n+{after}\n";

    [Fact]
    public void AutomaticUpdatesDoNotCreateFilesOrOpenTabs()
    {
        using var temp = new TemporaryDirectory();
        var controller = new CodexDiffArtifactController(temp.Path,
            (_, _, _) => throw new InvalidOperationException("Automatic updates must not open a tab"));
        controller.UpdateIfOpen("thread", Patch("sample.cs", "old", "new"));
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public void PerFileTabsStayWithTheirConversationAndUpdatesDoNotActivateThem()
    {
        using var temp = new TemporaryDirectory();
        var tabs = new Dictionary<string, Window>();
        var controller = new CodexDiffArtifactController(temp.Path, (before, after, title) =>
        {
            Assert.Equal(".cs", Path.GetExtension(after));
            return tabs[title] = new Window(File.ReadAllText(before), File.ReadAllText(after));
        });
        controller.Show("a", Patch("one.cs", "old", "new") + Patch("two.cs", "other", "edited"));
        Assert.Equal(2, tabs.Count);
        Assert.Equal(new[] { true }, tabs["one.cs"].Activations);
        Assert.Equal(new[] { false }, tabs["two.cs"].Activations);
        Assert.Equal("context\nold\n", tabs["one.cs"].Before);
        Assert.Equal("context\nnew\n", tabs["one.cs"].After);

        controller.UpdateIfOpen("b", Patch("one.cs", "old", "unrelated"));
        Assert.Equal("context\nnew\n", tabs["one.cs"].After);
        controller.UpdateIfOpen("a", Patch("one.cs", "old", "updated"));
        Assert.Equal("context\nupdated\n", tabs["one.cs"].After);
        Assert.Single(tabs["one.cs"].Activations);

        tabs["one.cs"].Closed = true;
        controller.UpdateIfOpen("a", Patch("one.cs", "old", "closed"));
        Assert.Equal("context\nupdated\n", tabs["one.cs"].After);
        controller.Show("a", Patch("one.cs", "old", "reopened"));
        Assert.Equal("context\nreopened\n", tabs["one.cs"].After);
    }

    [Fact]
    public void ParsesAddedAndDeletedFilesAndPreservesMissingFinalNewline()
    {
        var content = "diff --git a/new.cs b/new.cs\n--- /dev/null\n+++ b/new.cs\n@@ -0,0 +1 @@\n+new\n" +
            "diff --git a/old.cs b/old.cs\n--- a/old.cs\n+++ /dev/null\n@@ -1 +0,0 @@\n-old\n\\ No newline at end of file\n";

        Assert.Collection(CodexDiffArtifactController.Parse(content),
            added =>
            {
                Assert.Equal("new.cs", added.Path);
                Assert.Empty(added.Before);
                Assert.Equal("new\n", added.After);
            },
            deleted =>
            {
                Assert.Equal("old.cs", deleted.Path);
                Assert.Equal("old", deleted.Before);
                Assert.Empty(deleted.After);
            });
    }

    private sealed class Window : ICodexDiffWindow
    {
        public Window(string before, string after) { Before = before; After = after; }
        public string Before { get; private set; }
        public string After { get; private set; }
        public bool Closed { get; set; }
        public List<bool> Activations { get; } = new();

        public bool TryUpdate(string before, string after)
        {
            if (Closed) return false;
            Before = before;
            After = after;
            return true;
        }

        public void Show(bool activate) => Activations.Add(activate);
    }
}
