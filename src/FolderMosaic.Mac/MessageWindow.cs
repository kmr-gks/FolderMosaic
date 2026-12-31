using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace FolderMosaic;

/// <summary>Shows a message with an OK button.</summary>
internal sealed class MessageWindow : Window
{
    private MessageWindow(string title, string message)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var button = new Button
        {
            Content = "OK",
            IsDefault = true,
            IsCancel = true,
            MinWidth = 90,
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        button.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new(20),
            Spacing = 16,
            Children = { new TextBlock { Text = message, MaxWidth = 420, TextWrapping = TextWrapping.Wrap }, button },
        };
    }

    public static Task ShowAsync(Window owner, string message) =>
        new MessageWindow(owner.Title ?? "", message).ShowDialog(owner);
}
