using System;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CodexVsix.Services;

internal sealed class CodexWebViewStateStore
{
    private readonly string _stateFile;
    private readonly string _mutexName;

    public CodexWebViewStateStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexVsix", "official-webview-state.json"))
    {
    }

    internal CodexWebViewStateStore(string stateFile)
    {
        _stateFile = Path.GetFullPath(stateFile);
        _mutexName = ExtensionSettingsStore.BuildSettingsMutexName(_stateFile);
    }

    public JObject GetSnapshot() => WithLock(() =>
    {
        try { return ReadState(); }
        catch (JsonException) { return new JObject(); }
        catch (IOException) { return new JObject(); }
        catch (UnauthorizedAccessException) { return new JObject(); }
    });

    public JToken? Get(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return GetSnapshot()[key];
    }

    public void Set(string key, JToken? value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        WithLock(() =>
        {
            var state = ReadState();
            if (value is null || value.Type == JTokenType.Null || value.Type == JTokenType.Undefined)
            {
                state.Remove(key);
            }
            else
            {
                state[key] = value.DeepClone();
            }

            SaveState(state);
            return true;
        });
    }

    private T WithLock<T>(Func<T> operation)
    {
        using var mutex = new Mutex(false, _mutexName);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(5)))
            {
                throw new TimeoutException("Timed out waiting for the WebView state file.");
            }
        }
        catch (AbandonedMutexException) { }

        try { return operation(); }
        finally { mutex.ReleaseMutex(); }
    }

    private JObject ReadState() => File.Exists(_stateFile)
        ? JObject.Parse(File.ReadAllText(_stateFile))
        : new JObject();

    private void SaveState(JObject state)
    {
        var directory = Path.GetDirectoryName(_stateFile)!;
        Directory.CreateDirectory(directory);
        var temporary = _stateFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, state.ToString(Formatting.Indented));
            if (File.Exists(_stateFile)) File.Replace(temporary, _stateFile, null);
            else File.Move(temporary, _stateFile);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
