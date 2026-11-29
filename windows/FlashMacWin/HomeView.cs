using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FlashMacWin;

/// <summary>Home screen: centred brand header and five feature cards, admin switch in the footer.</summary>
public class HomeView : Grid
{
    public HomeView(MainWindow window)
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Soft brand glow at the top.
        var glow = new Border
        {
            Height = 340,
            VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush(Color.FromArgb(46, 107, 69, 219), Color.FromArgb(0, 26, 173, 179), 90),
            IsHitTestVisible = false,
        };
        Children.Add(glow);

        var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
        var tile = Ui.BrandTile(92);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(tile);
        var name = Ui.T("FlashMac", 42, FontWeights.Bold);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, 16, 0, 2);
        center.Children.Add(name);
        var tag = Ui.T("Give Your PC Room to Fly", 18, null, Theme.Sub);
        tag.HorizontalAlignment = HorizontalAlignment.Center;
        center.Children.Add(tag);

        // One row of five when wide enough, otherwise centred 3 + 2 (or 2 + 2 + 1) rows.
        var cards = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 30, 0, 0) };
        var cardViews = Features.All.Select(f => Card(f, () => window.Open(f))).ToList();
        var layout = "";
        void Arrange()
        {
            var width = ActualWidth - 48;
            int[] rowsSpec = width >= 5 * 218 ? new[] { 5 } : width >= 3 * 218 ? new[] { 3, 2 } : new[] { 2, 2, 1 };
            var key = string.Join(",", rowsSpec);
            if (key == layout) return;
            layout = key;
            foreach (var row in cards.Children.OfType<StackPanel>()) row.Children.Clear();
            cards.Children.Clear();
            var i = 0;
            foreach (var n in rowsSpec)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                for (var k = 0; k < n && i < cardViews.Count; k++) row.Children.Add(cardViews[i++]);
                cards.Children.Add(row);
            }
        }
        Arrange();
        SizeChanged += (_, _) => Arrange();
        center.Children.Add(cards);

        if (!Mole.Available)
        {
            var warn = Ui.Banner("The cleanup engine is missing from the FlashMac folder. Please download FlashMac again and keep the \"mole\" folder next to FlashMac.exe.", Theme.Red);
            warn.Margin = new Thickness(0, 24, 0, 0);
            warn.MaxWidth = 640;
            center.Children.Add(warn);
        }

        Children.Add(new ScrollViewer { Content = center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });

        var footer = new DockPanel { LastChildFill = false };
        var admin = Ui.AdminSwitch(window);
        DockPanel.SetDock(admin, Dock.Right);
        footer.Children.Add(admin);
        var bar = new Border
        {
            Background = Theme.Bar,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 12, 24, 12),
            Child = footer,
        };
        SetRow(bar, 1);
        Children.Add(bar);
    }

    static Border Card(Feature f, Action open)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tile = Ui.Tile(f, 60);
        tile.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(tile);

        var arrow = Ui.T("→", 18, FontWeights.SemiBold, Theme.Faint);
        arrow.HorizontalAlignment = HorizontalAlignment.Right;
        arrow.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(arrow);

        var title = Ui.T(f.Title(), 20, FontWeights.Bold);
        Grid.SetRow(title, 2);
        grid.Children.Add(title);
        var sub = Ui.T(f.Subtitle(), 13, null, Theme.Sub, wrap: true);
        sub.Height = 36;
        Grid.SetRow(sub, 3);
        grid.Children.Add(sub);

        var card = new Border
        {
            Width = 200,
            Height = 190,
            Margin = new Thickness(9),
            Padding = new Thickness(18),
            CornerRadius = new CornerRadius(20),
            Background = Theme.Card,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = grid,
            ToolTip = f.Subtitle(),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
            Focusable = true,
        };
        card.MouseEnter += (_, _) => { card.BorderBrush = f.Brush(); card.Background = Theme.CardHover; arrow.Foreground = f.Brush(); ((ScaleTransform)card.RenderTransform).ScaleX = ((ScaleTransform)card.RenderTransform).ScaleY = 1.03; };
        card.MouseLeave += (_, _) => { card.BorderBrush = Theme.Line; card.Background = Theme.Card; arrow.Foreground = Theme.Faint; ((ScaleTransform)card.RenderTransform).ScaleX = ((ScaleTransform)card.RenderTransform).ScaleY = 1; };
        card.MouseLeftButtonUp += (_, _) => open();
        card.KeyDown += (_, e) => { if (e.Key == Key.Enter || e.Key == Key.Space) open(); };
        return card;
    }
}
