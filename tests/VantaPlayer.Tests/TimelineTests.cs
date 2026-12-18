using VantaPlayer.Core.Services;
using Xunit;
namespace VantaPlayer.Tests;

public class TimelineTests
{
    [Theory]
    [InlineData(-1,0)]
    [InlineData(10,1000)]
    [InlineData(50,5000)]
    [InlineData(90,9000)]
    [InlineData(104,10000)]
    public void OnlyReleaseCommits(double x, long expected)
    {
        var t = new Timeline();
        Assert.True(t.Begin(10000,true));
        for(int i=0;i<100;i++) Assert.Equal(i*100L,t.Preview(i,100));
        Assert.False(t.Accept(500,0));
        Assert.Equal(expected,t.Finish(x,100));
        Assert.Null(t.Finish(25,100));
    }

    [Fact] public void CaptureLossOrSwitchCancels()
    {
        var t = new Timeline();
        Assert.False(t.Begin(0,true));
        Assert.False(t.Begin(100,false));
        Assert.True(t.Begin(100,true));
        t.Reset();
        Assert.Null(t.Finish(80,100));
        Assert.True(t.Begin(500,true));
    }

    [Fact] public void NewerSeekReplacesPendingTarget()
    {
        var t = new Timeline();
        t.Commit(2000,10);
        t.Commit(15000,30);
        Assert.False(t.Accept(2000,40));
        Assert.True(t.Accept(15100,50));
        t.Commit(4000,60);
        Assert.True(t.Accept(17000,2000));
    }

    [Fact] public void HoldsAndJitterDoNotWakeChrome()
    {
        Assert.False(Timeline.Reveal(true,false,25,20));
        Assert.False(Timeline.Reveal(false,true,25,20));
        Assert.False(Timeline.Reveal(false,false,2,2));
        Assert.True(Timeline.Reveal(false,false,8,0));
        var h = new HoldSpeedState();
        for(int i=0;i<100;i++)
        {
            Assert.Equal(2f,h.Activate(1.25f,2f));
            Assert.Equal(1.25f,h.Release());
            Assert.Null(h.Release());
        }
    }
}
