using VantaPlayer.Core.Services;
using VantaPlayer.Core.Models;
using Xunit;

namespace VantaPlayer.Tests;

public class StabilityTests
{
    [Fact]
    public void DefaultsRevealOnMovementButNotOnKeys()
    {
        var defaults = new AppSettings();
        Assert.True(defaults.RevealAnywhere);
        Assert.True(OverlayPolicy.Reveal(Intent.Pointer,true,false,defaults.RevealAnywhere,false));
        Assert.False(OverlayPolicy.Reveal(Intent.Shortcut,true,false,true,false));
        Assert.Equal(5,defaults.SeekSeconds);
        Assert.Equal(2.0,defaults.AutoHideSeconds);
    }
    [Fact]
    public void ShutdownDrainsEveryEpisode()
    {
        var writes = new OrderedProgress();
        var saved = new int[40];
        for(int i=0;i<40;i++)
        {
            int index=i;
            writes.Submit(i.ToString(),()=>saved[index]=1);
            writes.Submit(i.ToString(),()=>saved[index]=2);
        }
        writes.Flush();
        Assert.All(saved,n=>Assert.Equal(2,n));
    }
    [Fact]
    public void FailedNativeReadCannotLeaveSeekLocked()
    {
        var timeline=new Timeline();
        timeline.Commit(2000,0);
        Assert.False(timeline.Accept(-1,2000));
        Assert.Null(timeline.Pending);
    }
    [Fact]
    public void RateAwareForwardToleranceDoesNotAcceptBackwardsJumps()
    {
        var t=new Timeline();
        t.Commit(12000,0,2);
        Assert.False(t.Accept(11000,250));
        Assert.True(t.Accept(12500,250));
    }
    [Fact]
    public void LongEpisodeCardsRemainDistinct()
    {
        var item = new MediaItem { Title = "Along the Coast - A Very Long Episode Name", Path = "Along the Coast Season 2 Episode 6.mp4" };
        Assert.StartsWith("S02E06", item.CardTitle);
        item.Path = "Along the Coast Season 2 Episode 5.mp4";
        Assert.StartsWith("S02E05", item.CardTitle);
        item.Path = "Along the Coast.mp4";
        Assert.Equal(item.Title, item.CardTitle);
    }

    [Fact]
    public void HistoryTimeAndProgressAgree()
    {
        var item = new MediaItem {PositionMs=65000,DurationMs=3900000};
        Assert.Equal("1:05 / 1:05:00",item.WatchTime);
        Assert.Equal(1d/60,item.Progress,5);
    }
}
