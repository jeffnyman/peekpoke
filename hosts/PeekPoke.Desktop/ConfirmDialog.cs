using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace PeekPoke.Desktop;

/// <summary>
/// A small window that asks a yes-or-no question and waits for the
/// answer. Closing it any other way counts as no.
/// </summary>
internal sealed class ConfirmDialog : Window
{
    /// <summary>Creates the window.</summary>
    /// <param name="question">What to ask.</param>
    /// <param name="yes">What the button that goes ahead says.</param>
    /// <param name="no">What the button that backs out says. It's the one Enter and Esc press.</param>
    public ConfirmDialog(string question, string yes, string no)
    {
        Title = "PeekPoke";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        CanMinimize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var goAhead = new Button { Content = yes };
        goAhead.Click += (_, _) => Close(true);

        // Backing out is the safe answer, so it's the one a stray key
        // gets.
        var backOut = new Button { Content = no, IsDefault = true, IsCancel = true };
        backOut.Click += (_, _) => Close(false);

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { goAhead, backOut },
                },
            },
        };
    }
}
