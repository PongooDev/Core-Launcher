namespace Core.Launcher.Tests;

/// <summary>Corey's sheet as the launcher reads it: every name in it leads somewhere, and outfits follow the pose's rules.</summary>
public sealed class CoreyArtTests
{
    private static readonly CoreyArt Art = CoreyArt.Shared;

    [Fact]
    public void EveryNameInTheFileLeadsSomewhere()
    {
        Assert.All(Art.Anims.Values, anim =>
        {
            Assert.NotEmpty(anim.Frames);
            Assert.Contains(anim.Next, Art.Anims.Keys);
            Assert.All(anim.Wear.Values, piece => Assert.Contains(piece, Art.Pieces.Keys));
        });
        Assert.All(Art.Looks, look =>
        {
            Assert.Contains(look.Idle, Art.Anims.Keys);
            Assert.All(look.Pieces, piece => Assert.Contains(piece, Art.Pieces.Keys));
        });
        Assert.All(Enumerable.Range(1, 15), season => Assert.Single(Art.Looks, look => look.Season == season));
    }

    [Fact]
    public void FramesFollowTheirTimes()
    {
        var wave = Art.Anims["wave"];
        Assert.Equal(1200, wave.Length);
        Assert.Same(wave.Frames[0], wave.At(0));
        Assert.Same(wave.Frames[1], wave.At(120));
        Assert.Same(wave.Frames[^1], wave.At(60_000));
        var walk = Art.Anims["walk"];
        Assert.Same(walk.Frames[1], walk.At(walk.Length * 3 + 130));
    }

    [Fact]
    public void AnOutfitMakesWayForThePose()
    {
        var spy = Art.Look("s12").Pieces;
        Assert.Equal(["suit", "shades"], Art.Worn(Art.Anims["idle"], spy).Select(piece => piece.Name));
        Assert.Contains("hardhat", Art.Worn(Art.Anims["build"], ["crown"]).Select(piece => piece.Name));
        Assert.DoesNotContain("crown", Art.Worn(Art.Anims["build"], ["crown"]).Select(piece => piece.Name));
        Assert.NotEmpty(Art.Worn(Art.Anims["idle"], ["cube"]));
        Assert.Empty(Art.Worn(Art.Anims["walk"], ["cube"]));
    }

    [Fact]
    public void HisPixelsStayWholeOnEveryScreen()
    {
        Assert.Equal(3, CoreyArt.Scale(3, 1));
        Assert.Equal(4 / 1.25, CoreyArt.Scale(3, 1.25));
        Assert.Equal(3, CoreyArt.Scale(3, 2));
    }
}
