using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CodexVsix.Services;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace CodexVsix.UI;

internal sealed class CodexTextAttachmentDialog : DialogWindow
{
    internal CodexTextAttachmentDialog(CodexTextAttachment attachment)
    {
        Title = "Attach " + attachment.Name;
        Width = 740;
        Height = 470;
        MinWidth = 450;
        MinHeight = 290;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var layout = new DockPanel { Margin = new Thickness(12) };
        var footer = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(buttons, Dock.Right);
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 78 };
        var insert = new Button { Content = "Add to draft", IsDefault = true, MinWidth = 95, Margin = new Thickness(0, 0, 8, 0) };
        foreach (var button in new[] { insert, cancel })
        {
            button.SetResourceReference(StyleProperty, VsResourceKeys.ButtonStyleKey);
            buttons.Children.Add(button);
        }
        footer.Children.Add(buttons);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        footer.Children.Add(status);

        var preview = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            Text = attachment.Text,
            FontFamily = new FontFamily("Consolas"),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        AutomationProperties.SetName(preview, "Text attachment preview");
        preview.SetResourceReference(StyleProperty, VsResourceKeys.TextBoxStyleKey);
        layout.Children.Add(preview);
        Content = layout;

        string CurrentText() => preview.SelectionLength > 0 ? preview.SelectedText : attachment.Text;

        void UpdateSelection()
        {
            var selection = preview.SelectionLength > 0;
            var length = CurrentText().Length;
            insert.IsEnabled = length <= CodexTextAttachment.AttachmentLimit && (!attachment.Truncated || selection);
            var previewNote = attachment.Truncated ? "Preview shows the start of the file. " : string.Empty;
            status.Text = previewNote + (insert.IsEnabled
                ? (selection ? $"Selection · {length:N0} characters" : $"Whole file · {length:N0} characters")
                : $"Select up to {CodexTextAttachment.AttachmentLimit:N0} characters to add.");
        }

        preview.SelectionChanged += (_, _) => UpdateSelection();
        insert.Click += (_, _) =>
        {
            SelectedText = CurrentText();
            DialogResult = true;
        };
        UpdateSelection();
    }

    internal string SelectedText { get; private set; } = string.Empty;
}
