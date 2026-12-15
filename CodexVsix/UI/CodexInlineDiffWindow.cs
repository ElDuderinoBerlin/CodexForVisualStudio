using System;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Differencing;
using CodexVsix.Services;

namespace CodexVsix.UI;

internal sealed class CodexInlineDiffWindow : ICodexDiffWindow
{
    private readonly IVsWindowFrame _frame;
    private readonly IWpfDifferenceViewer _viewer;

    private CodexInlineDiffWindow(IVsWindowFrame frame, IWpfDifferenceViewer viewer)
    {
        _frame = frame;
        _viewer = viewer;
    }

    internal static ICodexDiffWindow? Open(string before, string after, string title)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (Package.GetGlobalService(typeof(SVsDifferenceService)) is not IVsDifferenceService service) return null;

        var flags = __VSDIFFSERVICEOPTIONS.VSDIFFOPT_DoNotShow |
            __VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary | __VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary;
        var caption = title.Replace("{", "{{").Replace("}", "}}");
        var frame = service.OpenComparisonWindow2(before, after, caption, caption, null, null, null, null, (uint)flags);
        if (frame is null) return null;
        if (ErrorHandler.Succeeded(frame.GetProperty((int)__VSFPROPID.VSFPROPID_DocView, out var view))
            && view is IVsDifferenceCodeWindow codeWindow && codeWindow.DifferenceViewer is { } viewer)
        {
            viewer.ViewMode = DifferenceViewMode.Inline;
            return new CodexInlineDiffWindow(frame, viewer);
        }

        frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave);
        return null;
    }

    public bool TryUpdate(string before, string after)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (_viewer.IsClosed) return false;

        var buffers = _viewer.DifferenceBuffer;
        return Replace(buffers.BaseLeftBuffer, before) && Replace(buffers.BaseRightBuffer, after);
    }

    public void Show(bool activate)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        ErrorHandler.ThrowOnFailure(activate ? _frame.Show() : _frame.ShowNoActivate());
    }

    private static bool Replace(ITextBuffer buffer, string content)
    {
        var snapshot = buffer.CurrentSnapshot;
        if (string.Equals(snapshot.GetText(), content, StringComparison.Ordinal)) return true;
        using var edit = buffer.CreateEdit();
        if (!edit.Replace(0, snapshot.Length, content)) return false;
        edit.Apply();
        return !edit.Canceled;
    }
}
