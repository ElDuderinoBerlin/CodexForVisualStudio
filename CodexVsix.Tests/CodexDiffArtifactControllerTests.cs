using System;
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
        var controller = new CodexDiffArtifactController(
            (_, _) => throw new InvalidOperationException("Automatic updates must not open a tab"));
        controller.UpdateIfOpen("thread", CodexDiffArtifactController.Index(Patch("sample.cs", "old", "new")));
    }

    [Fact]
    public void OneTabPerConversationListsAllFilesAndUpdatesWithoutActivating()
    {
        var first = CodexDiffArtifactController.Index(Patch("one.cs", "old", "new") + Patch("two.cs", "other", "edited"));
        var window = new Window(first);
        var created = 0;
        var controller = new CodexDiffArtifactController((_, _) => { created++; return window; });
        controller.Show("a", first, "workspace");
        Assert.Equal(1, created);
        Assert.Equal(new[] { "one.cs", "two.cs" }, window.Patch.Paths);
        Assert.Equal("context\nedited\n", window.Patch.ReadFile("two.cs")!.After);

        var update = CodexDiffArtifactController.Index(Patch("one.cs", "old", "updated") + Patch("two.cs", "other", "edited"));
        controller.UpdateIfOpen("b", update);
        Assert.Same(first, window.Patch);
        controller.UpdateIfOpen("a", update);
        Assert.Same(update, window.Patch);
        Assert.True(update.HasSameFile(first, "two.cs"));
        Assert.False(update.HasSameFile(first, "one.cs"));
        Assert.Equal("context\nupdated\n", window.Patch.ReadFile("one.cs")!.After);
        Assert.Equal(1, window.Activations);

        window.Close();
        controller.UpdateIfOpen("a", first);
        Assert.Same(update, window.Patch);
    }

    [Fact]
    public void OneHundredOpenCloseCyclesRemoveEveryWindowFromTheRegistry()
    {
        var patch = CodexDiffArtifactController.Index(Patch("one.cs", "old", "new"));
        Window? latest = null;
        using var controller = new CodexDiffArtifactController((file, _) => latest = new Window(file));
        for (var index = 0; index < 100; index++)
        {
            var key = "chat-" + index;
            controller.Show(key, patch, "workspace");
            Assert.Equal(1, controller.OpenWindowCount);
            Assert.True(controller.IsOpen(key));
            Assert.IsType<Window>(latest).Close();
            Assert.Equal(0, controller.OpenWindowCount);
            Assert.False(controller.IsOpen(key));
        }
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
                Assert.False(added.CanUndo);
            },
            deleted =>
            {
                Assert.Equal("old.cs", deleted.Path);
                Assert.Equal("old", deleted.Before);
                Assert.Empty(deleted.After);
                Assert.False(deleted.CanUndo);
            });
    }

    private sealed class Window : ICodexDiffWindow
    {
        public Window(CodexDiffArtifactController.PatchIndex patch) => Patch = patch;
        public CodexDiffArtifactController.PatchIndex Patch { get; private set; }
        public event Action? Closed;
        public bool IsOpen { get; private set; } = true;
        public int Activations { get; private set; }
        public void SetPatch(CodexDiffArtifactController.PatchIndex patch) => Patch = patch;
        public void Show() => Activations++;
        public void Close()
        {
            IsOpen = false;
            Closed?.Invoke();
        }
    }
}
