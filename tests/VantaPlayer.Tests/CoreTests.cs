using VantaPlayer.Core.Input;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;
using Xunit;

namespace VantaPlayer.Tests;

public class NaturalSortTests
{
    [Fact]
    public void Episode2_SortsBefore_Episode10()
    {
        var list = new List<string> { "Episode 10.mkv", "Episode 2.mkv", "Episode 1.mkv" };
        list.Sort(NaturalStringComparer.Instance);
        Assert.Equal(new[] { "Episode 1.mkv", "Episode 2.mkv", "Episode 10.mkv" }, list);
    }

    [Fact]
    public void Comparison_IsCaseInsensitive()
    {
        Assert.Equal(0, NaturalStringComparer.Instance.Compare("abc", "ABC"));
    }
}

public class EpisodeParserTests
{
    [Theory]
    [InlineData("Show.Name.S01E02.1080p.mkv", 1, 2)]
    [InlineData("show s2e10.mp4", 2, 10)]
    [InlineData("Show 1x05.avi", 1, 5)]
    [InlineData("[Group] Anime Title - 07 [1080p].mkv", 0, 7)]
    [InlineData("Anime EP12.mkv", 0, 12)]
    public void Parses_Common_Patterns(string name, int season, int episode)
    {
        Assert.True(EpisodeParser.TryParse(name, out int s, out int e));
        Assert.Equal(season, s);
        Assert.Equal(episode, e);
    }

    [Fact]
    public void Resolution_IsNotMistaken_ForEpisode()
    {
        Assert.False(EpisodeParser.TryParse("Movie 1920x1080.mkv", out _, out _));
    }

    [Fact]
    public void Sort_OrdersEpisodesNumerically()
    {
        var sorted = EpisodeParser.Sort(new[] { "/tv/Show S01E10.mkv", "/tv/Show S01E02.mkv", "/tv/Show S01E01.mkv" });
        Assert.Equal("/tv/Show S01E01.mkv", sorted[0]);
        Assert.Equal("/tv/Show S01E02.mkv", sorted[1]);
        Assert.Equal("/tv/Show S01E10.mkv", sorted[2]);
    }

    [Fact]
    public void Sort_PutsEpisodesBeforeUnparsedNames()
    {
        var sorted = EpisodeParser.Sort(new[] { "/tv/Bonus.mkv", "/tv/Show S01E01.mkv" });
        Assert.Equal("/tv/Show S01E01.mkv", sorted[0]);
    }
}

public class SubtitleFinderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vanta-test-" + Guid.NewGuid().ToString("N"));

    public SubtitleFinderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Finds_SameName_Subtitles()
    {
        var video = Path.Combine(_dir, "Movie.mkv");
        File.WriteAllText(video, "x");
        File.WriteAllText(Path.Combine(_dir, "Movie.srt"), "x");
        File.WriteAllText(Path.Combine(_dir, "Movie.en.ass"), "x");
        File.WriteAllText(Path.Combine(_dir, "Other.srt"), "x");

        var found = SubtitleFinder.Find(video).Select(Path.GetFileName).ToList();
        Assert.Contains("Movie.srt", found);
        Assert.Contains("Movie.en.ass", found);
        Assert.DoesNotContain("Other.srt", found);
    }

    [Fact]
    public void Prefers_Idx_Over_Sub()
    {
        var video = Path.Combine(_dir, "Film.avi");
        File.WriteAllText(video, "x");
        File.WriteAllText(Path.Combine(_dir, "Film.idx"), "x");
        File.WriteAllText(Path.Combine(_dir, "Film.sub"), "x");

        var found = SubtitleFinder.Find(video).Select(Path.GetFileName).ToList();
        Assert.Contains("Film.idx", found);
        Assert.DoesNotContain("Film.sub", found);
    }

    [Fact]
    public void Looks_In_Subs_Folder()
    {
        var video = Path.Combine(_dir, "Show.mp4");
        File.WriteAllText(video, "x");
        Directory.CreateDirectory(Path.Combine(_dir, "Subs"));
        File.WriteAllText(Path.Combine(_dir, "Subs", "Show.srt"), "x");

        Assert.Single(SubtitleFinder.Find(video));
    }

    [Fact]
    public void Missing_Folder_Returns_Empty()
    {
        Assert.Empty(SubtitleFinder.Find(Path.Combine(_dir, "nope", "x.mkv")));
    }
}

public class TrackCyclerTests
{
    private static readonly int[] Tracks = { 1, 2 };

    [Fact]
    public void Next_Cycles_English_Hindi_Off_English()
    {
        Assert.Equal(2, TrackCycler.Next(Tracks, 1));
        Assert.Equal(-1, TrackCycler.Next(Tracks, 2));
        Assert.Equal(1, TrackCycler.Next(Tracks, -1));
    }

    [Fact]
    public void Previous_Cycles_Backwards()
    {
        Assert.Equal(-1, TrackCycler.Previous(Tracks, 1));
        Assert.Equal(2, TrackCycler.Previous(Tracks, -1));
        Assert.Equal(1, TrackCycler.Previous(Tracks, 2));
    }

    [Fact]
    public void No_Tracks_Stays_Off()
    {
        Assert.Equal(-1, TrackCycler.Next(Array.Empty<int>(), -1));
    }

    [Fact]
    public void Unknown_Current_Starts_From_First()
    {
        Assert.Equal(1, TrackCycler.Next(Tracks, 99));
    }
}

public class TrackNameFormatterTests
{
    [Theory]
    [InlineData("Track 1 - [English]", "English")]
    [InlineData("Disable", "Off")]
    [InlineData("Track 2", "Subtitle 2")]
    [InlineData("[Hindi] - Forced", "Hindi - Forced")]
    public void Formats_Names(string raw, string expected)
    {
        Assert.Equal(expected, TrackNameFormatter.Friendly(raw, 2, "Subtitle"));
    }

    [Fact]
    public void Empty_Name_Gets_Ordinal()
    {
        Assert.Equal("Audio 3", TrackNameFormatter.Friendly("", 3, "Audio"));
    }
}

public class HoldSpeedStateTests
{
    [Fact]
    public void DefaultBoostPreservesSavedRate()
    {
        Assert.Equal(2d, new AppSettings().HoldSpeed);
        Assert.Equal(1.5d, System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"HoldSpeed":1.5}""")!.HoldSpeed);
        var state = new HoldSpeedState();
        Assert.Equal(2f, state.Activate(1.25f, 2f));
        Assert.Equal(1.25f, state.Release());
    }
    [Fact]
    public void Release_Restores_Original_Speed()
    {
        var s = new HoldSpeedState();
        Assert.Equal(1.5f, s.Activate(1.25f, 1.5f));
        Assert.True(s.IsActive);
        Assert.Equal(1.25f, s.Release());
        Assert.False(s.IsActive);
    }

    [Fact]
    public void Second_Activate_Keeps_First_Saved_Speed()
    {
        var s = new HoldSpeedState();
        s.Activate(1.0f, 1.5f);
        s.Activate(1.5f, 2.0f);
        Assert.Equal(1.0f, s.Release());
    }

    [Fact]
    public void Release_Without_Activation_Is_Null()
    {
        Assert.Null(new HoldSpeedState().Release());
    }

    [Fact]
    public void Release_Twice_Only_Restores_Once()
    {
        var s = new HoldSpeedState();
        s.Activate(1.0f, 2.0f);
        Assert.NotNull(s.Release());
        Assert.Null(s.Release());
    }
}

public class ResumePolicyTests
{
    [Fact] public void Disabled_Starts_At_Zero() => Assert.Equal(0, ResumePolicy.ResolveStart(600000, 3600000, false, 95));
    [Fact] public void Very_Early_Position_Starts_At_Zero() => Assert.Equal(0, ResumePolicy.ResolveStart(3000, 3600000, true, 95));
    [Fact] public void Mid_Video_Resumes() => Assert.Equal(600000, ResumePolicy.ResolveStart(600000, 3600000, true, 95));
    [Fact] public void Almost_Finished_Restarts() => Assert.Equal(0, ResumePolicy.ResolveStart(3500000, 3600000, true, 95));
    [Fact] public void Completed_Check() => Assert.True(ResumePolicy.IsCompleted(960, 1000, 95));
    [Fact] public void Not_Completed_Check() => Assert.False(ResumePolicy.IsCompleted(500, 1000, 95));
}

public class PlaybackSpeedTests
{
    [Fact] public void Next_Moves_To_Next_Preset() => Assert.Equal(1.25f, PlaybackSpeeds.Next(1.0f));
    [Fact] public void Next_Stops_At_Max() => Assert.Equal(4.0f, PlaybackSpeeds.Next(4.0f));
    [Fact] public void Previous_Moves_Down() => Assert.Equal(0.75f, PlaybackSpeeds.Previous(1.0f));
    [Fact] public void Previous_Stops_At_Min() => Assert.Equal(0.25f, PlaybackSpeeds.Previous(0.25f));
    [Fact] public void Clamp_Limits_Range() => Assert.Equal(4.0f, PlaybackSpeeds.Clamp(9f));
    [Fact] public void Format_Is_Short() => Assert.Equal("1.5x", PlaybackSpeeds.Format(1.5f));
    [Fact] public void Format_Whole_Number() => Assert.Equal("2x", PlaybackSpeeds.Format(2f));
}

public class TimeFormatTests
{
    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65000, "1:05")]
    [InlineData(3723000, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void Formats(long ms, string expected) => Assert.Equal(expected, TimeFormat.Format(ms));
}

public class ShortcutMapTests
{
    [Fact]
    public void Defaults_Match_Specification()
    {
        var map = ShortcutMap.CreateDefault();
        Assert.True(map.TryGetAction(Gesture.Create("S"), out var a) && a == ShortcutAction.NextSubtitle);
        Assert.True(map.TryGetAction(Gesture.Create("S", shift: true), out a) && a == ShortcutAction.PreviousSubtitle);
        Assert.True(map.TryGetAction(Gesture.Create("S", ctrl: true, shift: true), out a) && a == ShortcutAction.LoadSubtitle);
        Assert.True(map.TryGetAction(Gesture.Create("Space"), out a) && a == ShortcutAction.PlayPause);
        Assert.True(map.TryGetAction(Gesture.Create("Left", shift: true), out a) && a == ShortcutAction.SeekBackLarge);
        Assert.True(map.TryGetAction(Gesture.Create(",", ctrl: true), out a) && a == ShortcutAction.OpenSettings);
        Assert.True(map.TryGetAction(Gesture.Create("0"), out a) && a == ShortcutAction.SpeedReset);
    }

    [Fact]
    public void Defaults_Have_No_Duplicates()
    {
        var map = ShortcutMap.CreateDefault();
        var all = ShortcutCatalog.All.Select(a => map.GetGesture(a)).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void Duplicate_Assignment_Is_Rejected()
    {
        var map = ShortcutMap.CreateDefault();
        bool ok = map.TrySet(ShortcutAction.Mute, Gesture.Create("F"), out var conflict);
        Assert.False(ok);
        Assert.Equal(ShortcutAction.Fullscreen, conflict);
        Assert.Equal(Gesture.Create("M"), map.GetGesture(ShortcutAction.Mute));
    }

    [Fact]
    public void Valid_Assignment_Works_And_Roundtrips_As_Override()
    {
        var map = ShortcutMap.CreateDefault();
        Assert.True(map.TrySet(ShortcutAction.Mute, Gesture.Create("X", ctrl: true), out _));
        var overrides = map.ToOverrides();
        Assert.Single(overrides);

        var loaded = ShortcutMap.FromOverrides(overrides);
        Assert.Equal(Gesture.Create("X", ctrl: true), loaded.GetGesture(ShortcutAction.Mute));
    }

    [Fact]
    public void Corrupt_Overrides_Are_Ignored()
    {
        var overrides = new Dictionary<string, string>
        {
            ["Mute"] = "F",              // conflicts with Fullscreen
            ["NotAnAction"] = "Q",
            ["NextVideo"] = ""
        };
        var map = ShortcutMap.FromOverrides(overrides);
        Assert.Equal(Gesture.Create("M"), map.GetGesture(ShortcutAction.Mute));
    }

    [Fact]
    public void Gesture_Parse_And_ToString()
    {
        Assert.True(Gesture.TryParse("ctrl+shift+s", out var g));
        Assert.Equal("Ctrl+Shift+S", g.ToString());
        Assert.False(Gesture.TryParse("", out _));
    }
}

public class DisplayMathTests
{
    [Fact]
    public void Fit_Uses_Automatic_Scale_When_Not_Zoomed()
    {
        var p = DisplayMath.Compute(DisplayMode.Fit, 1920, 1080, 1280, 720);
        Assert.Null(p.AspectRatio);
        Assert.Null(p.CropGeometry);
        Assert.Equal(0f, p.Scale);
    }

    [Fact]
    public void Fit_Zoom_Scales_From_Fit_Size()
    {
        var p = DisplayMath.Compute(DisplayMode.Fit, 1920, 1080, 960, 540, zoom: 2.0);
        Assert.Equal(1.0f, p.Scale, 3);
    }

    [Fact]
    public void Fill_Crops_To_Window_Shape()
    {
        var p = DisplayMath.Compute(DisplayMode.Fill, 1920, 1080, 1920, 1200);
        Assert.Equal("8:5", p.CropGeometry);
        Assert.Null(p.AspectRatio);
    }

    [Fact]
    public void Stretch_Forces_Window_Aspect()
    {
        var p = DisplayMath.Compute(DisplayMode.Stretch, 1920, 1080, 1000, 500);
        Assert.Equal("2:1", p.AspectRatio);
        Assert.Null(p.CropGeometry);
    }

    [Fact]
    public void Original_Is_One_To_One()
    {
        var p = DisplayMath.Compute(DisplayMode.Original, 1920, 1080, 800, 600);
        Assert.Equal(1.0f, p.Scale);
    }

    [Fact]
    public void Unknown_Video_Size_Is_Safe()
    {
        var p = DisplayMath.Compute(DisplayMode.Fill, 0, 0, 800, 600);
        Assert.Equal(0f, p.Scale);
        Assert.Null(p.CropGeometry);
    }

    [Fact]
    public void Aspect_Preset_Applies_In_Fit()
    {
        var p = DisplayMath.Compute(DisplayMode.Fit, 1920, 1080, 800, 600, aspectPreset: "4:3");
        Assert.Equal("4:3", p.AspectRatio);
    }

    [Fact]
    public void Mode_Cycle_Visits_All_Modes()
    {
        var m = DisplayMode.Fit;
        var seen = new HashSet<DisplayMode>();
        for (int i = 0; i < 4; i++) { seen.Add(m); m = DisplayMath.NextMode(m); }
        Assert.Equal(4, seen.Count);
        Assert.Equal(DisplayMode.Fit, m);
    }
}

public class PlaybackQueueTests
{
    [Fact]
    public void Navigates_Forward_And_Back()
    {
        var q = new PlaybackQueue();
        q.Set(new[] { "a", "b", "c" }, 1);
        Assert.Equal("b", q.Current);
        Assert.True(q.HasNext);
        Assert.True(q.HasPrevious);
        Assert.Equal("c", q.MoveNext());
        Assert.False(q.HasNext);
        Assert.Null(q.MoveNext());
        Assert.Equal("b", q.MovePrevious());
    }

    [Fact]
    public void Start_Index_Is_Clamped()
    {
        var q = new PlaybackQueue();
        q.Set(new[] { "a", "b" }, 99);
        Assert.Equal("b", q.Current);
    }

    [Fact]
    public void Empty_Queue_Is_Safe()
    {
        var q = new PlaybackQueue();
        q.Set(Array.Empty<string>(), 0);
        Assert.Null(q.Current);
        Assert.False(q.HasNext);
    }
}

public class FolderScannerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vanta-scan-" + Guid.NewGuid().ToString("N"));

    public FolderScannerTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllText(Path.Combine(_dir, "Show S01E02.mkv"), "x");
        File.WriteAllText(Path.Combine(_dir, "Show S01E01.mkv"), "x");
        File.WriteAllText(Path.Combine(_dir, "notes.txt"), "x");
        File.WriteAllText(Path.Combine(_dir, "sub", "Extra.mp4"), "x");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void Recursive_Scan_Finds_Only_Videos()
    {
        var files = FolderScanner.Scan(_dir, true, CancellationToken.None);
        Assert.Equal(3, files.Count);
        Assert.DoesNotContain(files, f => f.EndsWith("notes.txt"));
    }

    [Fact]
    public void NonRecursive_Scan_Skips_Subfolders()
    {
        Assert.Equal(2, FolderScanner.Scan(_dir, false, CancellationToken.None).Count);
    }

    [Fact]
    public void Scan_Can_Be_Cancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => FolderScanner.Scan(_dir, true, cts.Token));
    }

    [Fact]
    public void Scan_Orders_Episodes()
    {
        var files = FolderScanner.Scan(_dir, false, CancellationToken.None);
        Assert.EndsWith("Show S01E01.mkv", files[0]);
    }
}
