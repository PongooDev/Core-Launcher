using System.Windows;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// A small pixel drawing of an island at night, made from its id, so each island keeps its own shape. The ground follows
/// the island's kind, buildings stand on one that was built on, and a free slot is open sea.
/// </summary>
public sealed class IslandPicture : FrameworkElement
{
    private const int Cell = 4;
    private const int Rows = 19;
    private const int SeaRow = 15;

    private static readonly Color Dark = Color.FromRgb(0x14, 0x12, 0x2E);

    public static readonly DependencyProperty IdProperty = Register(nameof(Id), "");
    public static readonly DependencyProperty KindProperty = Register(nameof(Kind), "");
    public static readonly DependencyProperty BuiltProperty = Register(nameof(Built), false);
    public static readonly DependencyProperty GoneProperty = Register(nameof(Gone), false);

    private static DependencyProperty Register<T>(string name, T value) =>
        DependencyProperty.Register(name, typeof(T), typeof(IslandPicture), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Id
    {
        get => (string)GetValue(IdProperty);
        set => SetValue(IdProperty, value);
    }

    /// <summary>The island's name with its template, "Arctic Island 1 CreativePlot:…".</summary>
    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public bool Built
    {
        get => (bool)GetValue(BuiltProperty);
        set => SetValue(BuiltProperty, value);
    }

    public bool Gone
    {
        get => (bool)GetValue(GoneProperty);
        set => SetValue(GoneProperty, value);
    }

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 260 : available.Width, Rows * Cell);

    protected override void OnRender(DrawingContext drawing)
    {
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        var columns = (int)Math.Ceiling(ActualWidth / Cell);
        var random = new Random(Seed(Id));
        // Only the upper corners are the tile's round ones.
        drawing.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight + 20), 8, 8));
        void Fill(int x, int y, int width, int height, Color color) =>
            drawing.DrawRectangle(Frozen(Gone ? Grey(color) : color), null, new Rect(x * Cell, y * Cell, width * Cell, height * Cell));

        Fill(0, 0, columns, 6, Color.FromRgb(0x17, 0x11, 0x38));
        Fill(0, 6, columns, 5, Color.FromRgb(0x24, 0x17, 0x4C));
        Fill(0, 11, columns, 4, Color.FromRgb(0x3A, 0x20, 0x66));
        for (var star = 0; star < 9; ++star)
        {
            Fill(random.Next(columns), random.Next(9), 1, 1, Color.FromRgb(0x8D, 0x83, 0xC4));
        }

        var moon = random.Next(columns * 2 / 3, Math.Max(columns * 2 / 3 + 1, columns - 6));
        var light = Color.FromRgb(0xF1, 0xE7, 0xD0);
        Fill(moon + 1, 1, 2, 4, light);
        Fill(moon, 2, 4, 2, light);
        Fill(moon + 1, 2, 1, 1, Color.FromRgb(0xC9, 0xBC, 0xAE));

        Fill(0, SeaRow, columns, Rows - SeaRow, Color.FromRgb(0x23, 0x3A, 0x7D));
        for (var wave = 0; wave < columns / 4; ++wave)
        {
            Fill(random.Next(columns), random.Next(SeaRow + 1, Rows), random.Next(2, 5), 1, Color.FromRgb(0x36, 0x57, 0xA6));
        }

        if (Built || Gone)
        {
            DrawLand(random, columns, Fill);
        }

        drawing.Pop();
    }

    private void DrawLand(Random random, int columns, Action<int, int, int, int, Color> fill)
    {
        var (top, side) = Ground(Kind);
        var width = Math.Min(columns - 6, random.Next(30, 40));
        var left = random.Next(3, Math.Max(4, columns / 2 - width / 3));
        var heights = new int[width];
        var height = 1;
        for (var x = 0; x < width; ++x)
        {
            // Rises to a hill and falls to a beach.
            var most = Math.Min(Math.Min(x / 2 + 1, (width - 1 - x) / 2 + 1), 5);
            height = Math.Clamp(height + random.Next(-1, 2) + (x < width / 2 ? 1 : 0), 1, most);
            heights[x] = height;
        }

        for (var x = 0; x < width; ++x)
        {
            fill(left + x, SeaRow - heights[x], 1, 1, top);
            fill(left + x, SeaRow - heights[x] + 1, 1, heights[x], side);
        }

        fill(left - 1, SeaRow, width + 2, 1, Color.FromRgb(0x5B, 0x7F, 0xC9));

        for (var tree = 0; tree < 3; ++tree)
        {
            var x = random.Next(3, width - 3);
            var foot = SeaRow - heights[x];
            fill(left + x, foot - 2, 1, 2, Color.FromRgb(0x5C, 0x3B, 0x2E));
            fill(left + x - 1, foot - 3, 3, 1, Mix(top, Dark, 0.3));
            fill(left + x, foot - 4, 1, 1, Mix(top, Dark, 0.15));
        }

        var spot = width / 2 + random.Next(-6, 5);
        var floor = SeaRow - heights[spot];
        var wall = Color.FromRgb(0xC2, 0x8B, 0x55);
        var beam = Mix(wall, Dark, 0.35);
        var lit = Color.FromRgb(0xFF, 0xD9, 0x7A);
        spot += left;
        switch (random.Next(3))
        {
            case 0:
                // A tower with a ramp up to it.
                var floors = random.Next(4, 7);
                fill(spot, floor - floors, 4, floors + 1, wall);
                fill(spot - 1, floor - floors - 1, 6, 1, beam);
                fill(spot + 1, floor - floors + 1, 1, 2, lit);
                for (var step = 0; step < 3; ++step)
                {
                    fill(spot + 4 + step, floor - 2 + step, 1, 3 - step, beam);
                }

                break;
            case 1:
                // A house with a pitched roof.
                fill(spot - 2, floor - 3, 8, 4, wall);
                fill(spot - 3, floor - 4, 10, 1, beam);
                fill(spot - 1, floor - 5, 6, 1, beam);
                fill(spot + 1, floor - 6, 2, 1, beam);
                fill(spot - 1, floor - 2, 2, 1, lit);
                fill(spot + 3, floor - 2, 1, 3, Dark);
                break;
            default:
                // Two boxes side by side, the higher one with a cone on top.
                fill(spot, floor - 5, 5, 6, wall);
                fill(spot, floor - 3, 5, 1, beam);
                fill(spot, floor - 6, 5, 1, beam);
                fill(spot + 1, floor - 7, 3, 1, beam);
                fill(spot + 2, floor - 8, 1, 1, beam);
                fill(spot + 2, floor - 5, 1, 1, lit);
                fill(spot - 4, floor - 2, 4, 3, Mix(wall, Dark, 0.15));
                fill(spot - 4, floor - 3, 4, 1, beam);
                break;
        }
    }

    internal static (Color Top, Color Side) Ground(string kind)
    {
        bool Has(params string[] words) => words.Any(word => kind.Contains(word, StringComparison.OrdinalIgnoreCase));
        return Has("arctic", "frost", "snow", "ice", "winter") ? (Color.FromRgb(0xE4, 0xEE, 0xF8), Color.FromRgb(0x7C, 0x92, 0xB4))
            : Has("desert", "arid", "canyon", "wasteland", "oasis") ? (Color.FromRgb(0xE2, 0xB3, 0x6A), Color.FromRgb(0x9A, 0x62, 0x3F))
            : Has("volcan", "caldera") ? (Color.FromRgb(0x6A, 0x50, 0x55), Color.FromRgb(0x3B, 0x2A, 0x33))
            : Has("the block", "theblock", "grid") ? (Color.FromRgb(0xA9, 0xB1, 0xC2), Color.FromRgb(0x5D, 0x64, 0x78))
            : (Color.FromRgb(0x63, 0xB3, 0x5B), Color.FromRgb(0x6B, 0x4A, 0x3C));
    }

    /// <summary>The same number for the same id in every run; string.GetHashCode isn't.</summary>
    internal static int Seed(string id) => (int)(id.Aggregate(2166136261u, (hash, letter) => unchecked((hash ^ letter) * 16777619u)) & int.MaxValue);

    private static Color Grey(Color color)
    {
        var grey = (byte)(color.R * 0.3 + color.G * 0.59 + color.B * 0.11);
        return Themes.Mix(color, Color.FromRgb(grey, grey, grey), 0.8);
    }

    private static Color Mix(Color from, Color to, double part) => Themes.Mix(from, to, part);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
