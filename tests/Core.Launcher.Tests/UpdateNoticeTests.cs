using Core.Launcher.Hosting.Components;

namespace Core.Launcher.Tests;

public sealed class UpdateNoticeTests
{
    private readonly FakeClock _clock = new();
    private readonly UpdateNotice _notice;

    public UpdateNoticeTests() => _notice = new UpdateNotice(_clock);

    private void Stage(OwnUpdateStage stage, int? percent = null, bool canGiveWay = false) => _notice.Follow(stage, "2.0.1", percent, canGiveWay);

    [Fact]
    public void ItShowsWhileTheUpdateGoesInAndNeverWhileItWaits()
    {
        Stage(OwnUpdateStage.None);
        Stage(OwnUpdateStage.Waiting);
        Assert.False(_notice.Visible);
        Stage(OwnUpdateStage.Updating, 40);
        Assert.Equal((true, "2.0.1", 40), (_notice.Visible, _notice.Version, _notice.Percent));
        Stage(OwnUpdateStage.Restarting);
        Assert.True(_notice.Visible);
        _clock.Turn(600);
        Assert.True(_notice.Visible); // until the window closes
    }

    [Theory]
    [InlineData(OwnUpdateStage.Failed)]
    [InlineData(OwnUpdateStage.Waiting)]
    public void ItGoesAwayAndNobodyWaitsForItWhenTheUpdateDoesNotGoIn(OwnUpdateStage stage)
    {
        Stage(OwnUpdateStage.Updating);
        _notice.Seen();
        var read = _notice.ReadAsync();
        Assert.False(read.IsCompleted);
        Stage(stage);
        Assert.False(_notice.Visible);
        Assert.True(read.IsCompleted);
        Assert.True(_notice.ReadAsync().IsCompleted);
        Assert.Equal(0, _clock.Waiting);
    }

    [Fact]
    public void ThereAreTwoSecondsToReadItFromWhenItIsOnTheScreen()
    {
        Stage(OwnUpdateStage.Updating);
        _clock.Turn(3);
        _notice.Seen();
        var read = _notice.ReadAsync();
        _clock.Turn(1.9);
        _notice.Seen(); // doesn't begin again
        Assert.False(read.IsCompleted);
        _clock.Turn(0.1);
        Assert.True(read.IsCompleted);
        Assert.True(_notice.Visible);
    }

    [Fact]
    public void AWindowThatNeverShowsItHoldsNothingUp()
    {
        Stage(OwnUpdateStage.Updating);
        var read = _notice.ReadAsync();
        _clock.Turn(9.9);
        Assert.False(read.IsCompleted);
        _clock.Turn(0.1);
        Assert.True(read.IsCompleted);
    }

    [Fact]
    public void NotNowComesOnASlowLineOnlyAndOnlyWhileItDownloads()
    {
        var changes = 0;
        _notice.Changed += () => ++changes;
        Stage(OwnUpdateStage.Updating, 3, canGiveWay: true);
        _clock.Turn(14.9);
        Assert.Equal((false, 1), (_notice.MayLeave, changes));
        _clock.Turn(0.1);
        Assert.Equal((true, 2), (_notice.MayLeave, changes));
        Stage(OwnUpdateStage.Updating, null);
        Assert.False(_notice.MayLeave);

        Stage(OwnUpdateStage.Waiting);
        Stage(OwnUpdateStage.Updating, 5, canGiveWay: true);
        Assert.False(_notice.MayLeave); // the next one begins from the start
    }
}
