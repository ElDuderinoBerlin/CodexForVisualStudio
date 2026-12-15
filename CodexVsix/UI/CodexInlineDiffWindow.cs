using System;
using System.IO;
using System.Runtime.InteropServices;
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
    private IWpfDifferenceViewer? _viewer;
    private Button? _undoButton;
    private TextBlock? _status;
    private CodexDiffArtifactController.FileDiff? _file;
    private bool _canUndoInWorkspace;
    private bool _undoPending;

    public CodexInlineDiffWindow() : base(null)
    {
        _layout.SetResourceReference(Panel.BackgroundProperty, VsBrushes.ToolWindowBackgroundKey);
        Content = _layout;
    }

    internal static ICodexDiffWindow? Open(CodexDiffArtifactController.FileDiff file,
        Func<CodexDiffArtifactController.FileDiff, Task<string?>>? undoAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var components = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(SComponentModel)) as IComponentModel;
        if (components is null) return null;

        var pane = CodexToolWindowManager.CreateDiffWindow(++_nextWindowId);
        if (pane?.Frame is not IVsWindowFrame frame) return null;

        ErrorHandler.ThrowOnFailure(frame.SetProperty((int)__VSFPROPID.VSFPROPID_FrameMode, VSFRAMEMODE.VSFM_MdiChild));
        pane.InitializeDiff(components, file, undoAsync);
        return pane;
    }

    private void InitializeDiff(IComponentModel components, CodexDiffArtifactController.FileDiff file,
        Func<CodexDiffArtifactController.FileDiff, Task<string?>>? undoAsync)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        Caption = file.Path;
        _file = file;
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

        var keep = CreateButton("Keep", "Keep these changes and close this comparison");
        keep.Click += (_, _) => CloseComparison();
        _undoButton = CreateButton("Undo", "Undo the displayed changes in this file");
        _canUndoInWorkspace = undoAsync is not null;
        _undoButton.IsEnabled = _canUndoInWorkspace && file.CanUndo;
        if (undoAsync is not null)
        {
            _undoButton.Click += (_, _) => UndoAsync(undoAsync).FileAndForget("CodexVsix/UndoInlineDiff");
        }
        _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);

        var bar = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 6, 12, 6) };
        bar.Children.Add(keep);
        bar.Children.Add(_undoButton);
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Bottom);
        _layout.Children.Add(bar);
        _layout.Children.Add(_viewer.VisualElement);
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
        try
        {
            var error = await undo(file);
            if (error is null) CloseComparison();
            else _status.Text = error;
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
        finally
        {
            _undoPending = false;
            _undoButton.IsEnabled = _canUndoInWorkspace && _file?.CanUndo == true;
        }
    }

    bool ICodexDiffWindow.TryUpdate(CodexDiffArtifactController.FileDiff file)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_viewer is null || _viewer.IsClosed) return false;
        if (_undoPending) return true;
        _file = file;
        if (_undoButton is not null) _undoButton.IsEnabled = _canUndoInWorkspace && file.CanUndo;
        if (_status is not null) _status.Text = string.Empty;
        var buffers = _viewer.DifferenceBuffer;
        buffers.BaseLeftBuffer.Replace(new Span(0, buffers.BaseLeftBuffer.CurrentSnapshot.Length), file.Before);
        buffers.BaseRightBuffer.Replace(new Span(0, buffers.BaseRightBuffer.CurrentSnapshot.Length), file.After);
        return true;
    }

    void ICodexDiffWindow.Show(bool activate)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(activate ? frame.Show() : frame.ShowNoActivate());
    }

    private void CloseComparison()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Frame is IVsWindowFrame frame) ErrorHandler.ThrowOnFailure(frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave));
    }

    protected override void OnClose()
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var viewer = _viewer;
        _viewer = null;
        if (viewer is not null && !viewer.IsClosed)
        {
            viewer.Close();
            viewer.DifferenceBuffer.Dispose();
        }
        base.OnClose();
    }
}
