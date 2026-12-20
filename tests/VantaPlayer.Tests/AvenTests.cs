using VantaPlayer.Core.Services;
using Xunit;
namespace VantaPlayer.Tests;

public sealed class AvenTests
{
    [Theory]
    [InlineData("Show.Season.2.Episode.11.mkv",2,11)]
    [InlineData("Show_3x7_1080p.mp4",3,7)]
    [InlineData("Season 12 Ep 004.mp4",12,4)]
    public void SeriesNames(string path,int season,int episode)
    {
        Assert.True(EpisodeParser.TryParse(path,out int s,out int e));
        Assert.Equal((season,episode),(s,e));
    }

    [Fact]
    public async Task ShutdownWriteComesLast()
    {
        var writer=new OrderedProgress();
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gate=new ManualResetEventSlim(false);
        long position=0;
        writer.Submit("file",()=>{started.SetResult();gate.Wait(TimeSpan.FromSeconds(4));position=1;});
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        for(int i=0;i<50;i++) writer.Submit("FILE",()=>position=2);
        gate.Set();
        writer.Submit("file",()=>position=3,true);
        Assert.Equal(3,position);
    }

    [Fact]
    public void DelayedSampleCannotReverseNewerSeek()
    {
        var t=new Timeline();
        int old=t.Commit(40000,10);
        int current=t.Commit(250,25);
        Assert.False(t.Confirm(old,40000,50));
        Assert.False(t.Confirm(current,40000,70));
        Assert.True(t.Confirm(current,270,95));
        Assert.Equal(270,t.Confirmed);
    }
}
