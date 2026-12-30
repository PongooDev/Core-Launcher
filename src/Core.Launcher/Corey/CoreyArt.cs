using System.IO;
using System.Resources;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Core.Launcher;

/// <summary>One picture of an animation: its cell, how long it shows (0 = a still) and where his anchors are in it.</summary>
public sealed record CoreyFrame(int Cell, int Ms, IReadOnlyDictionary<string, Point> Anchors, int? Under, int? Over);

public sealed record CoreyAnim(string Name, IReadOnlyList<CoreyFrame> Frames, bool Loop, string Next, bool Scene, IReadOnlyList<string> Hide, IReadOnlyDictionary<string, string> Wear)
{
    /// <summary>Once through, in milliseconds.</summary>
    public int Length { get; } = Frames.Sum(frame => frame.Ms);

    /// <summary>The frame showing <paramref name="ms"/> after the start; one that doesn't loop stays on its last.</summary>
    public CoreyFrame At(double ms) => Frames[IndexAt(Frames, ms, Loop)];

    internal static int IndexAt(IReadOnlyList<CoreyFrame> frames, double ms, bool loop)
    {
        var length = frames.Sum(frame => frame.Ms);
        if (length == 0)
        {
            return 0;
        }

        ms = Math.Max(0, ms);
        if (ms >= length)
        {
            if (!loop)
            {
                return frames.Count - 1;
            }

            ms %= length;
        }

        for (var index = 0; index < frames.Count; ++index)
        {
            ms -= frames[index].Ms;
            if (ms < 0)
            {
                return index;
            }
        }

        return frames.Count - 1;
    }
}

/// <summary>Something he wears or that stands beside him.</summary>
public sealed record CoreyPiece(string Name, string Slot, string Anchor, int Z, IReadOnlyList<CoreyFrame> Frames);

/// <summary>A named set of pieces. Season, Days, From/To and Easter say when it is his; see docs/agents/corey.md.</summary>
public sealed record CoreyLook(string Id, string Name, string Group, int Season, int Days, string? From, string? To, int Easter, IReadOnlyList<string> Pieces, string Idle);

/// <summary>
/// Corey's drawings: corey.json's animations, pieces and looks over the one sheet corey.png. Everything that shows him
/// draws through <see cref="Draw"/>, so an outfit sits right in every pose.
/// </summary>
public sealed class CoreyArt
{
    private static readonly Lazy<CoreyArt> Loaded = new(() =>
    {
        using var json = Open("corey.json");
        return new CoreyArt(json);
    });

    private static readonly Dictionary<string, BitmapSource> Pictures = [];

    private readonly Dictionary<int, ImageSource> _cells = [];
    private readonly Dictionary<string, Point> _rest;
    private readonly int _columns;

    internal CoreyArt(Stream json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        (Cell, _columns, Ground, Center) = (root.GetProperty("cell").GetInt32(), root.GetProperty("columns").GetInt32(), root.GetProperty("ground").GetInt32(), root.GetProperty("center").GetInt32());
        (GlowCenter, GlowSize) = (Place(root.GetProperty("glowCenter")), root.GetProperty("glowSize").GetDouble());
        _rest = root.GetProperty("rest").EnumerateObject().ToDictionary(anchor => anchor.Name, anchor => Place(anchor.Value));
        Anims = root.GetProperty("anims").EnumerateObject().ToDictionary(anim => anim.Name, ReadAnim);
        Pieces = root.GetProperty("pieces").EnumerateObject().ToDictionary(piece => piece.Name, piece => new CoreyPiece(piece.Name, Text(piece.Value, "slot")!,
            Text(piece.Value, "anchor")!, piece.Value.GetProperty("z").GetInt32(), ReadFrames(piece.Value)));
        Looks = [.. root.GetProperty("looks").EnumerateObject().Select(look => new CoreyLook(look.Name, Text(look.Value, "name")!, Text(look.Value, "group")!, Number(look.Value, "season"),
            Number(look.Value, "days"), Text(look.Value, "from"), Text(look.Value, "to"), Number(look.Value, "easter"), Names(look.Value, "pieces"), Text(look.Value, "idle") ?? "idle"))];
    }

    /// <summary>The launcher's own; read once, when first needed.</summary>
    public static CoreyArt Shared => Loaded.Value;

    /// <summary>The side of a cell, in his pixels.</summary>
    public int Cell { get; }

    /// <summary>The first pixel row under his feet.</summary>
    public int Ground { get; }

    public int Center { get; }

    public Point GlowCenter { get; }

    public double GlowSize { get; }

    public IReadOnlyDictionary<string, CoreyAnim> Anims { get; }

    public IReadOnlyDictionary<string, CoreyPiece> Pieces { get; }

    /// <summary>In the order of the file.</summary>
    public IReadOnlyList<CoreyLook> Looks { get; }

    public CoreyLook Look(string id) => Looks.FirstOrDefault(look => look.Id == id) ?? Looks[0];

    /// <summary>
    /// The whole number of screen pixels one of his pixels takes, back in units: sharp on 125 % and 150 % screens too.
    /// </summary>
    public static double Scale(int wanted, double dpiScale) => Math.Max(1, Math.Round(wanted * dpiScale)) / dpiScale;

    /// <summary>Where the cell's top left goes so that he stands with the middle of his feet on <paramref name="feet"/>.</summary>
    public Point Origin(Point feet, double scale) => new(feet.X - Center * scale, feet.Y - Ground * scale);

    /// <summary>
    /// Draws him <paramref name="ms"/> into an animation. <paramref name="pieceMs"/> is the pieces' own clock: a cape waves on
    /// whatever he does. The element needs BitmapScalingMode NearestNeighbor.
    /// </summary>
    public void Draw(DrawingContext drawing, string anim, double ms, IEnumerable<string> pieces, double pieceMs, Point origin, double scale)
    {
        var shown = Anims.TryGetValue(anim, out var found) ? found : Anims["idle"];
        var frame = shown.At(ms);
        Picture(drawing, frame.Under, origin, scale);
        var worn = Worn(shown, pieces);
        foreach (var piece in worn.Where(piece => piece.Z < 50))
        {
            Wear(drawing, piece, frame, pieceMs, origin, scale);
        }

        Picture(drawing, frame.Cell, origin, scale);
        foreach (var piece in worn.Where(piece => piece.Z >= 50))
        {
            Wear(drawing, piece, frame, pieceMs, origin, scale);
        }

        Picture(drawing, frame.Over, origin, scale);
    }

    /// <summary>His light, behind him. Smooth: draw it in an element that isn't NearestNeighbor.</summary>
    public void DrawGlow(DrawingContext drawing, Point origin, double scale)
    {
        var size = GlowSize * scale;
        drawing.DrawImage(Open("glow", "glow.png"), new Rect(origin.X + GlowCenter.X * scale - size / 2, origin.Y + GlowCenter.Y * scale - size / 2, size, size));
    }

    /// <summary>What he really wears in an animation, lowest first: some hide a slot, some bring their own hat, and a scene stays away while he moves.</summary>
    internal IReadOnlyList<CoreyPiece> Worn(CoreyAnim anim, IEnumerable<string> pieces)
    {
        var worn = pieces.Select(name => Pieces.GetValueOrDefault(name)).OfType<CoreyPiece>()
            .Where(piece => !anim.Hide.Contains(piece.Slot) && !anim.Wear.ContainsKey(piece.Slot) && (anim.Scene || piece.Slot != "scene"))
            .Concat(anim.Wear.Values.Select(name => Pieces.GetValueOrDefault(name)).OfType<CoreyPiece>());
        return [.. worn.OrderBy(piece => piece.Z)];
    }

    /// <summary>A picture of this folder by file name, decoded once.</summary>
    internal static BitmapSource Open(string key, string file)
    {
        if (!Pictures.TryGetValue(key, out var picture))
        {
            using var stream = Open(file);
            var decoded = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            picture = new FormatConvertedBitmap(decoded, PixelFormats.Pbgra32, null, 0);
            // A plain copy: the converter keeps the decoder's picture and converts again for every use.
            picture = new WriteableBitmap(picture);
            picture.Freeze();
            Pictures[key] = picture;
        }

        return picture;
    }

    /// <summary>Straight from the exe's resources: also without a WPF Application, as in the tests.</summary>
    internal static Stream Open(string file) => new ResourceManager("CoreLauncher.g", typeof(CoreyArt).Assembly).GetStream("assets/corey/" + file)
        ?? throw new FileNotFoundException(file);

    private void Wear(DrawingContext drawing, CoreyPiece piece, CoreyFrame body, double ms, Point origin, double scale)
    {
        var frame = piece.Frames[CoreyAnim.IndexAt(piece.Frames, ms, loop: true)];
        var moved = _rest.TryGetValue(piece.Anchor, out var rest) && body.Anchors.TryGetValue(piece.Anchor, out var now) ? now - rest : default;
        Picture(drawing, frame.Cell, origin + moved * scale, scale);
    }

    private void Picture(DrawingContext drawing, int? cell, Point origin, double scale)
    {
        if (cell is not { } number)
        {
            return;
        }

        if (!_cells.TryGetValue(number, out var picture))
        {
            picture = new CroppedBitmap(Open("sheet", "corey.png"), new Int32Rect(number % _columns * Cell, number / _columns * Cell, Cell, Cell));
            picture.Freeze();
            _cells[number] = picture;
        }

        drawing.DrawImage(picture, new Rect(origin.X, origin.Y, Cell * scale, Cell * scale));
    }

    private CoreyAnim ReadAnim(JsonProperty anim) => new(anim.Name, ReadFrames(anim.Value), !anim.Value.TryGetProperty("loop", out var loop) || loop.GetBoolean(),
        Text(anim.Value, "next") ?? "idle", anim.Value.TryGetProperty("scene", out var scene) && scene.GetBoolean(), Names(anim.Value, "hide"),
        anim.Value.TryGetProperty("wear", out var wear) ? wear.EnumerateObject().ToDictionary(piece => piece.Name, piece => piece.Value.GetString()!) : new Dictionary<string, string>());

    private IReadOnlyList<CoreyFrame> ReadFrames(JsonElement owner) => [.. owner.GetProperty("frames").EnumerateArray().Select(frame =>
    {
        var anchors = _rest.ToDictionary(anchor => anchor.Key, anchor => frame.TryGetProperty(anchor.Key, out var place) ? Place(place) : anchor.Value);
        return new CoreyFrame(Number(frame, "c"), Number(frame, "ms"), anchors, frame.TryGetProperty("under", out var under) ? under.GetInt32() : null,
            frame.TryGetProperty("over", out var over) ? over.GetInt32() : null);
    })];

    private static Point Place(JsonElement pair) => new(pair[0].GetDouble(), pair[1].GetDouble());

    private static string? Text(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) ? value.GetString() : null;

    private static int Number(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) ? value.GetInt32() : 0;

    private static IReadOnlyList<string> Names(JsonElement owner, string name) => owner.TryGetProperty(name, out var value) ? [.. value.EnumerateArray().Select(item => item.GetString()!)] : [];
}
