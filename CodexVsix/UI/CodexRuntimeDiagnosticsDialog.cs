using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CodexVsix.UI;

internal sealed class CodexRuntimeDiagnosticsDialog : DialogWindow
{
    internal CodexRuntimeDiagnosticsDialog(string details)
    {
        Title = "Codex Runtime Diagnostics";
        Width = 720;
        Height = 350;
        MinWidth = 390;
        MinHeight = 250;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new Thickness(12) };
        var close = new Button
        {
            Content = "Close",
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            MinWidth = 76,
            Margin = new Thickness(0, 10, 0, 0)
        };
        close.SetResourceReference(StyleProperty, VsResourceKeys.ButtonStyleKey);
        DockPanel.SetDock(close, Dock.Bottom);
        layout.Children.Add(close);
        var text = new TextBox
        {
            IsReadOnly = true,
            Text = details,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        AutomationProperties.SetName(text, "Codex runtime information");
        text.SetResourceReference(StyleProperty, VsResourceKeys.TextBoxStyleKey);
        layout.Children.Add(text);
        Content = layout;
    }
}
