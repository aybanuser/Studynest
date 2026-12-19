using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Views;

/// <summary>The Study List screen: one card per highlighted passage of the open notebook.</summary>
internal sealed partial class MainWindow
{
    private void ShowStudyList() => SwapBody(BuildStudyScreen);

    private Control BuildStudyScreen()
    {
        currentView = ViewKind.Study;
        UpdateNav();
        SetTitle("Study List");
        RefreshSide();

        var stack = new StackPanel { Spacing = 14, Margin = new Thickness(0, 6, 12, 12) };
        stack.Children.Add(Ui.Label("Review the important passages from " + selectedNotebook.Name, 15, false, Palette.Muted));

        // LOCK: a locked notebook must not reveal its highlights.
        if (locks.IsLocked(selectedNotebook))
        {
            stack.Children.Add(Ui.EmptyState("This notebook is locked. Unlock it to see its study list."));
            return new ScrollViewer { Content = stack };
        }

        var count = 0;
        // LOCK: also skip individual locked pages in an unlocked notebook.
        foreach (var page in service.GetHighlightedPages(selectedNotebook).Where(p => !locks.IsLocked(p)))
        {
            // One card per highlighted passage, so the Study List shows only the important parts, not whole pages.
            foreach (var text in page.GetHighlightedPassages())
            {
                var palette = count % Palette.CardTopColors.Length;

                var passage = new TextBlock
                {
                    Text = text,
                    FontSize = 16,
                    Foreground = Palette.Ink,
                    TextWrapping = TextWrapping.Wrap
                };
                var source = Ui.Label("From: " + page.Title + "  ·  click to open", 12, true, Palette.Muted);
                source.Margin = new Thickness(0, 12, 0, 0);

                var content = new StackPanel();
                content.Children.Add(passage);
                content.Children.Add(source);

                var card = new Border
                {
                    Background = Palette.Gradient(Palette.CardTopColors[palette], Palette.CardBottomColors[palette]),
                    CornerRadius = new CornerRadius(20),
                    Padding = new Thickness(26, 18),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = content
                };

                // Clicking the card opens the page it came from.
                var captured = page;
                card.Tapped += (_, e) =>
                {
                    e.Handled = true;
                    selectedPage = captured;
                    ShowPage();
                };

                stack.Children.Add(card);
                count++;
            }
        }

        if (count == 0)
            stack.Children.Add(Ui.EmptyState("No highlighted passages yet. Open a page and highlight key text."));

        return new ScrollViewer { Content = stack };
    }
}
