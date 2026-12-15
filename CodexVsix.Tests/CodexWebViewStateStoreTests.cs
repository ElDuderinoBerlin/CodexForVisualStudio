using System.IO;
using System.Threading.Tasks;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexWebViewStateStoreTests
{
    [Fact]
    public async Task ConcurrentStoresPreserveChangesToDifferentKeys()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var chat = new CodexWebViewStateStore(path);
        var settings = new CodexWebViewStateStore(path);
        Assert.Empty(chat.GetSnapshot());
        Assert.Empty(settings.GetSnapshot());

        await Task.WhenAll(
            Task.Run(() => chat.Set("pinnedThreadIds", new JArray("thread"))),
            Task.Run(() => settings.Set("preferredOpenTarget", new JValue("editor"))));

        Assert.Equal("thread", settings.Get("pinnedThreadIds")?[0]?.Value<string>());
        Assert.Equal("editor", chat.Get("preferredOpenTarget")?.Value<string>());
    }

    [Fact]
    public void FailedReplacementPreservesTheLastPersistedState()
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "state.json");
        var store = new CodexWebViewStateStore(path);
        store.Set("existing", new JValue("valid"));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => store.Set("new", new JValue(true)));
        }

        Assert.Equal("valid", store.Get("existing")?.Value<string>());
        Assert.Null(store.Get("new"));
        Assert.Single(Directory.GetFiles(temp.Path));
    }
}
