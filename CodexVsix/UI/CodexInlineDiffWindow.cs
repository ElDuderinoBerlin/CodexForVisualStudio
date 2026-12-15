using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using CodexVsix.Services;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Differencing;
using Microsoft.VisualStudio.Utilities;

namespace CodexVsix.UI;

[Guid("2377880D-43E3-4DFE-B5D7-5E9EDDA64B96")]
public sealed class CodexInlineDiffWindow : ToolWindowPane, ICodexDiffWindow
{
    private static int _nextWindowId;
    private readonly DockPanel _layout = new();
    private readonly ComboBox _filePicker = new() { MinWidth = 180, MaxWidth = 430, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ContentControl _editor = new();
    private IComponentModel? _components;
    private CodexDiffArtifactController.PatchIndex? _patch;
    private CodexDiffArtifactController.PatchIndex? _displayedPatch;
    private CancellationTokenSource? _pendingRender;
    private bool _updatingPicker;
    private bool _closed;
    private IWpfDifferenceViewer? _viewer;
    private Button? _keepButton;
    private Button? _undoButton;
    private Button? _redoButton;
    private TextBlock? _status;
    private CodexDiffArtifactController.FileDiff? _file;
    private bool _canApplyInWorkspace;
    private bool _actionPending;
    private readonly Dictionary<string, string> _undonePatches = new(StringComparer.Ordinal);
    private event Action? Closed;

    event Action? ICodexDiffWindow.Closed { add => Closed += value; remove => Closed -= value; }

    public CodexInlineDiffWindow() : base(null)
    {
        _layout.SetResourceReference(Panel.BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        Content = _layout;
    }

    internal static ICodexDiffWindow? Open(CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>>? applyAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var components = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
        if (components is null) return null;

        var pane = CodexToolWindowManager.CreateDiffWindow(++_nextWindowId);
        if (pane?.Frame is not IVsWindowFrame frame) return null;

        ErrorHandler.ThrowOnFailure(frame.SetProperty((int)__VSFPROPID.VSFPROPID_FrameMode, VSFRAMEMODE.VSFM_MdiChild));
        pane.InitializeDiff(components, patch, applyAsync);
        return pane;
    }

    private void InitializeDiff(IComponentModel components, CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>>? applyAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _components = components;
        _keepButton = CreateButton("Keep", "Keep the current file contents and close this comparison");
        _keepButton.Click += (_, _) => CloseComparison();
        _undoButton = CreateButton("Undo", "Undo the displayed changes in this file");
        _redoButton = CreateButton("Redo", "Reapply the displayed changes in this file");
        _canApplyInWorkspace = applyAsync is not null;
        if (applyAsync is not null)
        {
            _undoButton.Click += (_, _) => ApplyAsync(applyAsync, reverse: true).FileAndForget("CodexVsix/UndoInlineDiff");
            _redoButton.Click += (_, _) => ApplyAsync(applyAsync, reverse: false).FileAndForget("CodexVsix/RedoInlineDiff");
        }
        _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_filePicker, "Changed file");
        _filePicker.SelectionChanged += (_, _) =>
        {
            if (!_updatingPicker) RenderSelectedAsync().FileAndForget("CodexVsix/RenderSelectedDiff");
        };

        var bar = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 6, 12, 6) };
        bar.Children.Add(_filePicker);
        bar.Children.Add(_keepButton);
        bar.Children.Add(_undoButton);
        bar.Children.Add(_redoButton);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Bottom);
        _layout.Children.Add(bar);
        _layout.Children.Add(_editor);
        SetPatch(patch);
    }

    private void CreateViewer(IComponentModel components, CodexDiffArtifactController.FileDiff file)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ReleaseViewer();
        var contentTypes = components.GetService<IContentTypeRegistryService>();
        var extensions = components.GetService<IFileExtensionRegistryService>();
        var contentType = extensions.GetContentTypeForExtension(Path.GetExtension(file.Path));
        if (contentType is null || contentType.IsOfType("UNKNOWN")) contentType = contentTypes.GetContentType("text");
        var buffers = components.GetService<ITextBufferFactoryService>();
        var diff = components.GetService<IDifferenceBufferFactoryService>().CreateDifferenceBuffer(
            buffers.CreateTextBuffer(file.Before, contentType), buffers.CreateTextBuffer(file.After, contentType),
            new StringDifferenceOptions(), disableEditing: true, wrapLeftBuffer: true, wrapRightBuffer: true);
        _viewer = components.GetService<IWpfDifferenceViewerFactoryService>().CreateDifferenceView(diff, null);
        _viewer.ViewMode = DifferenceViewMode.Inline;
        _viewer.Options.SetOptionValue(DifferenceViewerOptions.HighlightModeId, DifferenceHighlightMode.WholeLine);
        _editor.Content = _viewer.VisualElement;
    }

    private static Button CreateButton(string label, string description)
    {
        var button = new Button { Content = label, ToolTip = description, MinWidth = 64, Margin = new Thickness(0, 0, 6, 0) };
        button.SetResourceReference(FrameworkElement.StyleProperty, VsResourceKeys.ButtonStyleKey);
        return button;
    }

    private async Task ApplyAsync(Func<CodexDiffArtifactController.FileDiff, bool, Task<string?>> apply, bool reverse)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_closed || _actionPending || _file is not { CanUndo: true } file || reverse == IsUndone(file)) return;
        _actionPending = true;
        UpdateActionButtons(null);
        _filePicker.IsEnabled = false;
        try
        {
            var error = await apply(file, reverse);
            if (_closed) return;
            if (error is null)
            {
                if (reverse) _undonePatches[file.Path] = file.Patch!;
                else _undonePatches.Remove(file.Path);
            }
            if (_status is not null) _status.Text = error ?? (reverse ? "Changes undone." : "Changes reapplied.");
        }
        catch (Exception ex)
        {
            if (_status is not null) _status.Text = ex.Message;
        }
        finally
        {
            _actionPending = false;
            _filePicker.IsEnabled = true;
            UpdateActionButtons(_file);
            if (!_closed && !ReferenceEquals(_patch, _displayedPatch))
            {
                RenderSelectedAsync().FileAndForget("CodexVsix/RenderDiffAfterPatchAction");
            }
        }
    }

    private bool IsUndone(CodexDiffArtifactController.FileDiff file) =>
        _undonePatches.TryGetValue(file.Path, out var patch) && string.Equals(patch, file.Patch, StringComparison.Ordinal);

    private void UpdateActionButtons(CodexDiffArtifactController.FileDiff? file)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var supported = _canApplyInWorkspace && !_actionPending && file?.CanUndo == true;
        var undone = supported && IsUndone(file!);
        if (_keepButton is not null) _keepButton.IsEnabled = !_actionPending;
        if (_undoButton is not null) _undoButton.IsEnabled = supported && !undone;
        if (_redoButton is not null) _redoButton.IsEnabled = undone;
    }

    bool ICodexDiffWindow.IsOpen => !_closed;

    void ICodexDiffWindow.SetPatch(CodexDiffArtifactController.PatchIndex patch)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        SetPatch(patch);
    }

    private void SetPatch(CodexDiffArtifactController.PatchIndex patch)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var selected = _filePicker.SelectedItem as string;
        if (_patch is null || !_patch.Paths.SequenceEqual(patch.Paths, StringComparer.Ordinal))
        {
            foreach (var removed in _undonePatches.Keys.Except(patch.Paths, StringComparer.Ordinal).ToArray()) _undonePatches.Remove(removed);
            _updatingPicker = true;
            try
            {
                _filePicker.ItemsSource = patch.Paths;
                _filePicker.SelectedItem = selected is not null && patch.Paths.Contains(selected, StringComparer.Ordinal)
                    ? selected : patch.Paths.FirstOrDefault();
            }
            finally { _updatingPicker = false; }
        }
        _patch = patch;
        RenderSelectedAsync().FileAndForget("CodexVsix/RenderUpdatedDiff");
    }

    private async Task RenderSelectedAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_closed || _actionPending || _patch is null) return;
        var patch = _patch;
        var path = _filePicker.SelectedItem as string;
        _pendingRender?.Cancel();
        if (path is null)
        {
            ReleaseViewer();
            _file = null;
            UpdateActionButtons(null);
            return;
        }

        if (_file?.Path == path && patch.HasSameFile(_displayedPatch, path))
        {
            _displayedPatch = patch;
            UpdateActionButtons(_file);
            return;
        }

        using var source = new CancellationTokenSource();
        _pendingRender = source;
        UpdateActionButtons(null);
        try
        {
            var file = await Task.Run(() => patch.ReadFile(path, source.Token), source.Token).ConfigureAwait(false);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(source.Token);
            if (_closed || file is null || _components is null) return;
            if (_viewer is null || _file?.Path != path)
            {
                Caption = path;
                CreateViewer(_components, file);
            }
            else
            {
                var buffers = _viewer.DifferenceBuffer;
                ReplaceChangedText(buffers.BaseLeftBuffer, _file.Before, file.Before);
                ReplaceChangedText(buffers.BaseRightBuffer, _file.After, file.After);
            }
            _file = file;
            _displayedPatch = patch;
            if (!IsUndone(file)) _undonePatches.Remove(file.Path);
            UpdateActionButtons(file);
            if (_status is not null) _status.Text = IsUndone(file) ? "Changes undone." : string.Empty;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        finally
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ReferenceEquals(_pendingRender, source)) _pendingRender = null;
        }
    }

    private static void ReplaceChangedText(ITextBuffer buffer, string oldText, string newText)
    {
        if (!string.Equals(oldText, newText, StringComparison.Ordinal))
            buffer.Replace(new Span(0, buffer.CurrentSnapshot.Length), newText);
    }

    void ICodexDiffWindow.Show()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(frame.Show());
    }

    private void CloseComparison()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave));
    }

    protected override void OnClose()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_closed) { base.OnClose(); return; }
        _closed = true;
        _pendingRender?.Cancel();
        try { ReleaseViewer(); }
        finally
        {
            _layout.Children.Clear();
            _filePicker.ItemsSource = null;
            _components = null;
            _keepButton = null;
            _undoButton = null;
            _redoButton = null;
            _undonePatches.Clear();
            _status = null;
            _file = null;
            _patch = null;
            _displayedPatch = null;
            var handler = Closed;
            Closed = null;
            handler?.Invoke();
            base.OnClose();
        }
    }

    private void ReleaseViewer()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var viewer = _viewer;
        _viewer = null;
        _editor.Content = null;
        if (viewer is not null && !viewer.IsClosed)
        {
            var difference = viewer.DifferenceBuffer;
            viewer.Close();
            difference.Dispose();
        }
    }
}
