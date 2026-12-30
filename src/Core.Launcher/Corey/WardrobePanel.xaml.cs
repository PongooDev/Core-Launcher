using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Core.Launcher;

/// <summary>Settings: what Corey wears, and the first start's tour and intro again. Counts at once.</summary>
public partial class WardrobePanel : UserControl
{
    private readonly LauncherParts _parts;
    private bool _stale = true;

    public WardrobePanel(LauncherParts parts)
    {
        _parts = parts;
        InitializeComponent();
        // Settings' panels are made anew with each visit, the parts stay: listen only while on screen.
        Loaded += (_, _) =>
        {
            parts.Look.Changed += Show;
            parts.Wardrobe.Changed += Show;
            Show();
        };
        Unloaded += (_, _) =>
        {
            parts.Look.Changed -= Show;
            parts.Wardrobe.Changed -= Show;
        };
        Show();
    }

    internal void Show()
    {
        var look = _parts.Look.Current;
        Season.IsChecked = look.MatchSeason;
        SeasonRow.Hint = CoreySheet.Shared.Looks[_parts.Wardrobe.Season] is { Season: not null } season ? $"{season.Name}, from the build you picked on Home" : "The build on Home has no look of its own";
        var items = _parts.Wardrobe.Items();
        if (_stale || Outfits.Children.Count != items.Count)
        {
            _stale = false;
            Outfits.Children.Clear();
            foreach (var item in items)
            {
                Outfits.Children.Add(Tile(item));
            }
        }

        foreach (var (tile, item) in Outfits.Children.Cast<ToggleButton>().Zip(items))
        {
            tile.IsEnabled = item.Owned;
            tile.IsChecked = item.Worn;
            tile.Tag = item.Owned || item.Days == 0 ? item.Name : $"{item.Days} days";
            tile.ToolTip = item.Owned ? item.When : item.How;
            AutomationProperties.SetName(tile, item.Owned ? item.When is null ? item.Name : $"{item.Name}, {item.When}" : $"{item.Name}: {item.How}");
        }
    }

    private ToggleButton Tile(WardrobeItem item)
    {
        var picture = new SpriteView(2, glow: false) { IsHitTestVisible = false };
        if (item.Id != Wardrobe.Llama)
        {
            picture.Wear(CoreySheet.Shared.Looks[item.Id].Pieces, 0);
        }

        // One still picture: nothing here has a clock.
        picture.Play(item.Id == Wardrobe.Llama ? "llama_idle" : "idle", 0);
        picture.MoveTo(new Point(49, 84));
        var tile = new ToggleButton { Content = new Canvas { ClipToBounds = true, Children = { picture } } };
        tile.SetResourceReference(StyleProperty, "OutfitButton");
        ToolTipService.SetShowOnDisabled(tile, true);
        tile.Click += (_, _) =>
        {
            _parts.Wardrobe.Choose(item.Id);
            Show();
        };
        return tile;
    }

    private void OnSeason(object sender, RoutedEventArgs e) => _parts.Wardrobe.MatchSeason(Season.IsChecked == true);

    private void OnTour(object sender, RoutedEventArgs e) => _parts.Welcome.StartTour();

    private void OnIntro(object sender, RoutedEventArgs e) => _parts.Welcome.PlayIntro();
}
