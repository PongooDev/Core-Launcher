using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>One picture of an animation: the cell, how long it stays, and where his head, face, body and hand are in it.</summary>
public sealed record SpriteFrame
{
    [JsonPropertyName("c")] public int Cell { get; init; }

    /// <summary>0 = a still picture.</summary>
    public int Ms { get; init; }

    public int[]? Head { get; init; }

    public int[]? Face { get; init; }

    public int[]? Body { get; init; }

    public int[]? Hand { get; init; }

    public int? Under { get; init; }

    public int? Over { get; init; }

    public int[]? Anchor(string name) => name switch { "head" => Head, "face" => Face, "body" => Body, "hand" => Hand, _ => null };
}

public sealed record SpriteAnimation
{
    public bool Loop { get; init; } = true;

    public string Next { get; init; } = "idle";

    /// <summary>The look's scene (cube, rift, shark) is drawn with it.</summary>
    public bool Scene { get; init; }

    public string[] Hide { get; init; } = [];

    /// <summary>Slot to piece: worn instead of the look's own (hard hat, nightcap).</summary>
    public Dictionary<string, string> Wear { get; init; } = [];

    public SpriteFrame[] Frames { get; init; } = [];

    public double Length => Frames.Sum(frame => (double)frame.Ms);
}

public sealed record SpritePiece
{
    public string Slot { get; init; } = "";

    public string Anchor { get; init; } = "ground";

    public int Z { get; init; }

    public SpriteFrame[] Frames { get; init; } = [];
}

/// <summary>An outfit: pieces that go together. The conditions (days, season, dates) are the wardrobe's business.</summary>
public sealed record SpriteLook
{
    public string Name { get; init; } = "";

    public string Group { get; init; } = "";

    public int? Days { get; init; }

    public int? Season { get; init; }

    /// <summary>Month-day, both included; from after to runs over New Year.</summary>
    public string? From { get; init; }

    public string? To { get; init; }

    /// <summary>A second time in the year.</summary>
    public string? AgainFrom { get; init; }

    public string? AgainTo { get; init; }

    /// <summary>Days before and after Easter Sunday.</summary>
    public int? Easter { get; init; }

    public string[] Pieces { get; init; } = [];

    /// <summary>What he does now and then in it.</summary>
    public string Idle { get; init; } = "idle";
}

/// <summary>
/// Corey's pictures (Assets/Corey, made by tools/corey): what corey.json says and the cells of corey.png. The format is in
/// tools/corey's comments. Cells are unpacked when first drawn.
/// </summary>
public sealed class CoreySheet
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private static readonly Lazy<CoreySheet> Own = new(Load);

    private readonly Dictionary<int, int[]> _cells = [];
    private BitmapSource? _picture;

    public int Cell { get; init; }

    public int Columns { get; init; }

    /// <summary>The first row under his feet.</summary>
    public int Ground { get; init; }

    public int Center { get; init; }

    public int[] GlowCenter { get; init; } = [];

    public int GlowSize { get; init; }

    public Dictionary<string, int[]> Rest { get; init; } = [];

    public Dictionary<string, SpriteAnimation> Anims { get; init; } = [];

    public Dictionary<string, SpritePiece> Pieces { get; init; } = [];

    public Dictionary<string, SpriteLook> Looks { get; init; } = [];

    /// <summary>The app's own, read once, on whatever thread asks first.</summary>
    public static CoreySheet Shared => Own.Value;

    public static CoreySheet Parse(Stream json) => JsonSerializer.Deserialize<CoreySheet>(json, Options)!;

    public static ImageSource Picture(string file)
    {
        using var stream = Application.GetResourceStream(Address(file)).Stream;
        var picture = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        picture.Freeze();
        return picture;
    }

    private static CoreySheet Load()
    {
        using var json = Application.GetResourceStream(Address("corey.json")).Stream;
        var sheet = Parse(json);
        sheet._picture = new FormatConvertedBitmap((BitmapSource)Picture("corey.png"), PixelFormats.Pbgra32, null, 0);
        sheet._picture.Freeze();
        return sheet;
    }

    private static Uri Address(string file) => new($"/CoreLauncher;component/Assets/Corey/{file}", UriKind.Relative);

    /// <summary>
    /// Puts one frame together, the look's pieces around him, into <paramref name="target"/> (a cell of Pbgra32 pixels).
    /// </summary>
    public void Compose(int[] target, string animation, int frame, IReadOnlyList<string> pieces, double pieceClock)
    {
        Array.Clear(target);
        var anim = Anims[animation];
        var picture = anim.Frames[frame];
        Copy(target, picture.Under, 0, 0);
        var worn = Worn(anim, pieces);
        foreach (var piece in worn.Where(piece => piece.Z < 50))
        {
            Copy(target, piece, picture, pieceClock);
        }

        Copy(target, picture.Cell, 0, 0);
        foreach (var piece in worn.Where(piece => piece.Z >= 50))
        {
            Copy(target, piece, picture, pieceClock);
        }

        Copy(target, picture.Over, 0, 0);
    }

    /// <summary>The pieces really drawn during an animation, lowest first.</summary>
    public List<SpritePiece> Worn(SpriteAnimation anim, IReadOnlyList<string> pieces)
    {
        var worn = new List<SpritePiece>();
        foreach (var name in pieces)
        {
            if (Pieces.TryGetValue(name, out var piece) && !anim.Hide.Contains(piece.Slot) && !anim.Wear.ContainsKey(piece.Slot) && (anim.Scene || piece.Slot != "scene"))
            {
                worn.Add(piece);
            }
        }

        foreach (var name in anim.Wear.Values)
        {
            worn.Add(Pieces[name]);
        }

        return [.. worn.OrderBy(piece => piece.Z)];
    }

    /// <summary>Which frame of a piece shows at a time, and when the next one is due.</summary>
    public static (int Frame, double Due) At(SpriteFrame[] frames, double clock)
    {
        var length = frames.Sum(frame => (double)frame.Ms);
        if (frames.Length < 2 || length <= 0)
        {
            return (0, double.PositiveInfinity);
        }

        var into = clock % length;
        var end = 0d;
        for (var index = 0; index < frames.Length; ++index)
        {
            end += frames[index].Ms;
            if (into < end)
            {
                return (index, clock - into + end);
            }
        }

        return (0, clock + 1);
    }

    private void Copy(int[] target, SpritePiece piece, SpriteFrame picture, double clock)
    {
        var rest = Rest[piece.Anchor];
        var at = picture.Anchor(piece.Anchor) ?? rest;
        Copy(target, piece.Frames[At(piece.Frames, clock).Frame].Cell, at[0] - rest[0], at[1] - rest[1]);
    }

    private void Copy(int[] target, int? cell, int right, int down)
    {
        if (cell is not { } index)
        {
            return;
        }

        var source = Pixels(index);
        if (right == 0 && down == 0)
        {
            for (var at = 0; at < source.Length; ++at)
            {
                if (source[at] != 0)
                {
                    target[at] = source[at];
                }
            }

            return;
        }

        for (var y = Math.Max(0, down); y < Math.Min(Cell, Cell + down); ++y)
        {
            for (var x = Math.Max(0, right); x < Math.Min(Cell, Cell + right); ++x)
            {
                if (source[(y - down) * Cell + x - right] is var pixel and not 0)
                {
                    target[y * Cell + x] = pixel;
                }
            }
        }
    }

    private int[] Pixels(int cell)
    {
        if (!_cells.TryGetValue(cell, out var pixels))
        {
            pixels = new int[Cell * Cell];
            _picture!.CopyPixels(new Int32Rect(cell % Columns * Cell, cell / Columns * Cell, Cell, Cell), pixels, Cell * 4, 0);
            _cells[cell] = pixels;
        }

        return pixels;
    }
}
