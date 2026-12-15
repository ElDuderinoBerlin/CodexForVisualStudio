using System;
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
    private Button? _undoButton;
    private TextBlock? _status;
    private CodexDiffArtifactController.FileDiff? _file;
    private bool _canUndoInWorkspace;
    private bool _undoPending;
    private event Action? Closed;

    event Action? ICodexDiffWindow.Closed { add => Closed += value; remove => Closed -= value; }

    public CodexInlineDiffWindow() : base(null)
    {
        _layout.SetResourceReference(Panel.BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        Content = _layout;
    }

    internal static ICodexDiffWindow? Open(CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, Task<string?>>? undoAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var components = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
        if (components is null) return null;

        var pane = CodexToolWindowManager.CreateDiffWindow(++_nextWindowId);
        if (pane?.Frame is not IVsWindowFrame frame) return null;

        ErrorHandler.ThrowOnFailure(frame.SetProperty((int)__VSFPROPID.VSFPROPID_FrameMode, VSFRAMEMODE.VSFM_MdiChild));
        pane.InitializeDiff(components, patch, undoAsync);
        return pane;
    }

    private void InitializeDiff(IComponentModel components, CodexDiffArtifactController.PatchIndex patch,
        Func<CodexDiffArtifactController.FileDiff, Task<string?>>? undoAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _components = components;
        var keep = CreateButton("Keep", "Keep these changes and close this comparison");
        keep.Click += (_, _) => CloseComparison();
        _undoButton = CreateButton("Undo", "Undo the displayed changes in this file");
        _canUndoInWorkspace = undoAsync is not null;
        if (undoAsync is not null)
        {
            _undoButton.Click += (_, _) => UndoAsync(undoAsync).FileAndForget("CodexVsix/UndoInlineDiff");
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
        bar.Children.Add(keep);
        bar.Children.Add(_undoButton);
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

    private async Task UndoAsync(Func<CodexDiffArtifactController.FileDiff, Task<string?>> undo)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (_file is not { CanUndo: true } file || _undoPending || _undoButton is null || _status is null) return;
        _undoPending = true;
        _undoButton.IsEnabled = false;
        _filePicker.IsEnabled = false;
        try
        {
            var error = await undo(file);
            if (_closed) return;
            if (error is null) CloseComparison();
            else if (_status is not null) _status.Text = error;
        }
        catch (Exception ex)
        {
            if (_status is not null) _status.Text = ex.Message;
        }
        finally
        {
            _undoPending = false;
            _filePicker.IsEnabled = true;
            if (_undoButton is not null) _undoButton.IsEnabled = _canUndoInWorkspace && _file?.CanUndo == true;
            if (!_closed && !ReferenceEquals(_patch, _displayedPatch))
            {
                RenderSelectedAsync().FileAndForget("CodexVsix/RenderDiffAfterUndo");
            }
        }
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
        if (_closed || _undoPending || _patch is null) return;
        var patch = _patch;
        var path = _filePicker.SelectedItem as string;
        _pendingRender?.Cancel();
        if (path is null)
        {
            ReleaseViewer();
            _file = null;
            if (_undoButton is not null) _undoButton.IsEnabled = false;
            return;
        }

        if (_file?.Path == path && patch.HasSameFile(_displayedPatch, path))
        {
            _displayedPatch = patch;
            if (_undoButton is not null) _undoButton.IsEnabled = _canUndoInWorkspace && _file.CanUndo;
            return;
        }

        using var source = new CancellationTokenSource();
        _pendingRender = source;
        if (_undoButton is not null) _undoButton.IsEnabled = false;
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
            if (_undoButton is not null) _undoButton.IsEnabled = _canUndoInWorkspace && file.CanUndo;
            if (_status is not null) _status.Text = string.Empty;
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
            _undoButton = null;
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
