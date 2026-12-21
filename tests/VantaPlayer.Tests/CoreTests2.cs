using VantaPlayer.Core.Concurrency;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;
using Xunit;

namespace VantaPlayer.Tests;

public class MediaFileTypesTests
{
    private static readonly string[] Video = { "mp4", "mkv", "avi", "mov", "wmv", "webm", "flv", "mpeg", "mpg", "m4v", "ts", "mts", "m2ts", "3gp", "vob", "ogv", "divx", "asf" };
    private static readonly string[] Audio = { "mp3", "flac", "wav", "aac", "ac3", "eac3", "dts", "ogg", "opus", "m4a", "mka" };

    [Fact]
    public void Every_Video_Extension_Is_Classified_As_Video_Only()
    {
        foreach (var e in Video)
        {
            var p = "C:\\x\\clip." + e.ToUpperInvariant();
            Assert.True(MediaFileTypes.IsVideo(p), e);
            Assert.False(MediaFileTypes.IsAudio(p), e);
            Assert.Equal(MediaKind.Video, MediaFileTypes.KindOf(p));
        }
    }

    [Fact]
    public void Every_Requested_Audio_Extension_Is_Classified_As_Audio_Only()
    {
        foreach (var e in Audio)
        {
            var p = "C:\\x\\song." + e;
            Assert.True(MediaFileTypes.IsAudio(p), e);
            Assert.False(MediaFileTypes.IsVideo(p), e);
            Assert.Equal(MediaKind.Audio, MediaFileTypes.KindOf(p));
            Assert.True(MediaFileTypes.IsPlayableMedia(p));
        }
    }

    [Fact]
    public void Video_And_Audio_Extension_Sets_Do_Not_Overlap()
    {
        Assert.Empty(MediaFileTypes.VideoExtensions.Intersect(MediaFileTypes.AudioExtensions, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Subtitles_And_Documents_Are_Not_Playable_Media()
    {
        Assert.False(MediaFileTypes.IsPlayableMedia("a.srt"));
        Assert.False(MediaFileTypes.IsPlayableMedia("a.txt"));
        Assert.False(MediaFileTypes.IsPlayableMedia("noextension"));
    }

    [Fact]
    public void Scope_Filters_Correctly()
    {
        Assert.True(MediaFileTypes.Matches("a.mp3", MediaScope.Audio));
        Assert.False(MediaFileTypes.Matches("a.mp3", MediaScope.Video));
        Assert.True(MediaFileTypes.Matches("a.mkv", MediaScope.Video));
        Assert.True(MediaFileTypes.Matches("a.mkv", MediaScope.All));
        Assert.True(MediaFileTypes.Matches("a.flac", MediaScope.All));
        Assert.False(MediaFileTypes.Matches("a.srt", MediaScope.All));
    }

    [Fact]
    public void Sql_Condition_Covers_Every_Audio_Extension_And_Quotes_Safely()
    {
        var sql = MediaFileTypes.AudioPathSqlCondition("path");
        foreach (var e in MediaFileTypes.AudioExtensions) Assert.Contains("LIKE '%" + e + "'", sql);
        Assert.False(sql.Contains(";"), "must be a plain condition");
        Assert.Equal(sql.Count(c => c == '\''), MediaFileTypes.AudioExtensions.Count * 2);
    }

    [Fact]
    public void Dialog_Filter_Lists_Both_Kinds()
    {
        var f = MediaFileTypes.MediaDialogFilter;
        Assert.Contains("*.mkv", f);
        Assert.Contains("*.flac", f);
        Assert.Contains("Audio files", f);
    }
}

public class AudioQueueTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vanta-audio-" + Guid.NewGuid().ToString("N"));

    public AudioQueueTests()
    {
        Directory.CreateDirectory(_dir);
        foreach (var n in new[] { "Track 10.mp3", "Track 2.mp3", "Track 1.flac", "Movie.mkv", "cover.jpg", "notes.srt" })
            File.WriteAllText(Path.Combine(_dir, n), "x");
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Audio_File_Queue_Contains_Only_Audio_In_Natural_Order()
    {
        var q = FolderScanner.ListSiblings(Path.Combine(_dir, "Track 2.mp3")).Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "Track 1.flac", "Track 2.mp3", "Track 10.mp3" }, q);
    }

    [Fact]
    public void Video_File_Queue_Does_Not_Include_Audio()
    {
        var q = FolderScanner.ListSiblings(Path.Combine(_dir, "Movie.mkv")).Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "Movie.mkv" }, q);
    }

    [Fact]
    public void Queue_Navigation_Works_For_Audio()
    {
        var files = FolderScanner.ListSiblings(Path.Combine(_dir, "Track 2.mp3"));
        var queue = new PlaybackQueue();
        queue.Set(files, files.FindIndex(f => f.EndsWith("Track 2.mp3")));
        Assert.True(queue.HasPrevious);
        Assert.True(queue.HasNext);
        Assert.EndsWith("Track 10.mp3", queue.MoveNext()!);
        Assert.False(queue.HasNext);
        Assert.EndsWith("Track 1.flac", queue.MoveTo(0)!);
    }
}

public class FolderScannerSafetyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "vanta-scan2-" + Guid.NewGuid().ToString("N"));

    public FolderScannerSafetyTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static bool TryLink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException || ex is PlatformNotSupportedException) { return false; }
    }

    [Fact]
    public void Scope_Audio_Returns_Only_Audio()
    {
        File.WriteAllText(Path.Combine(_dir, "a.mp3"), "x");
        File.WriteAllText(Path.Combine(_dir, "b.mkv"), "x");
        var files = FolderScanner.Scan(_dir, true, CancellationToken.None, null, MediaScope.Audio);
        Assert.Single(files);
    }

    [Fact]
    public void Linked_Subfolders_Are_Not_Followed()
    {
        var outside = Path.Combine(Path.GetTempPath(), "vanta-outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllText(Path.Combine(outside, "secret.mp4"), "x");
            File.WriteAllText(Path.Combine(_dir, "mine.mp4"), "x");
            if (!TryLink(Path.Combine(_dir, "link"), outside)) return;   // links cannot be created in this environment

            var files = FolderScanner.Scan(_dir, true, CancellationToken.None);
            Assert.Single(files);
            Assert.EndsWith("mine.mp4", files[0]);
        }
        finally { try { Directory.Delete(outside, true); } catch { } }
    }

    [Fact]
    public void Link_Loops_Do_Not_Hang_Or_Duplicate()
    {
        File.WriteAllText(Path.Combine(_dir, "movie.mp4"), "x");
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        File.WriteAllText(Path.Combine(_dir, "sub", "ep.mkv"), "x");
        TryLink(Path.Combine(_dir, "sub", "back"), _dir);     // sub/back -> root (a loop)

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var files = FolderScanner.Scan(_dir, true, cts.Token);
        Assert.Equal(2, files.Count);
        Assert.Equal(files.Count, files.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void The_Folder_The_User_Picked_Is_Scanned_Even_If_It_Is_A_Link()
    {
        var real = Path.Combine(_dir, "real");
        Directory.CreateDirectory(real);
        File.WriteAllText(Path.Combine(real, "a.mp4"), "x");
        var link = Path.Combine(_dir, "picked");
        if (!TryLink(link, real)) return;
        Assert.Single(FolderScanner.Scan(link, true, CancellationToken.None));
    }

    [Fact]
    public void Large_Folders_Are_Scanned_Completely()
    {
        for (int i = 0; i < 1500; i++) File.WriteAllText(Path.Combine(_dir, $"Episode {i:0000}.mkv"), "");
        for (int i = 0; i < 300; i++) File.WriteAllText(Path.Combine(_dir, $"note{i}.txt"), "");
        var files = FolderScanner.Scan(_dir, false, CancellationToken.None);
        Assert.Equal(1500, files.Count);
        Assert.EndsWith("Episode 0000.mkv", files[0]);
    }

    [Fact]
    public void Cancellation_Is_Prompt_On_Large_Trees()
    {
        for (int d = 0; d < 20; d++)
        {
            var sub = Path.Combine(_dir, "d" + d);
            Directory.CreateDirectory(sub);
            for (int i = 0; i < 50; i++) File.WriteAllText(Path.Combine(sub, $"f{i}.mkv"), "");
        }
        using var cts = new CancellationTokenSource();
        int reports = 0;
        var progress = new SyncProgress(_ => { if (++reports == 1) cts.Cancel(); });
        Assert.Throws<OperationCanceledException>(() => FolderScanner.Scan(_dir, true, cts.Token, progress));
    }

    private sealed class SyncProgress : IProgress<int>
    {
        private readonly Action<int> _a;
        public SyncProgress(Action<int> a) => _a = a;
        public void Report(int value) => _a(value);
    }
}

public class SerialWorkerTests
{
    [Fact]
    public void Work_Runs_In_Posting_Order()
    {
        using var w = new SerialWorker("t");
        var seen = new List<int>();
        for (int i = 0; i < 500; i++) { int n = i; w.Post(() => seen.Add(n)); }
        Assert.True(w.Drain(TimeSpan.FromSeconds(10)));
        Assert.Equal(Enumerable.Range(0, 500), seen);
    }

    [Fact]
    public void Work_Never_Overlaps_Even_When_Posted_From_Many_Threads()
    {
        using var w = new SerialWorker("t");
        int running = 0, maxRunning = 0, done = 0;
        var threads = Enumerable.Range(0, 4).Select(_ => new Thread(() =>
        {
            for (int i = 0; i < 50; i++)
                w.Post(() =>
                {
                    int now = Interlocked.Increment(ref running);
                    maxRunning = Math.Max(maxRunning, now);
                    Thread.Sleep(0);
                    Interlocked.Decrement(ref running);
                    Interlocked.Increment(ref done);
                });
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        Assert.True(w.Drain(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, maxRunning);
        Assert.Equal(200, done);
    }

    [Fact]
    public void A_Failing_Operation_Does_Not_Stop_The_Worker()
    {
        using var w = new SerialWorker("t");
        bool ran = false;
        w.Post(() => throw new InvalidOperationException("boom"));
        w.Post(() => ran = true);
        Assert.True(w.Drain(TimeSpan.FromSeconds(5)));
        Assert.True(ran);
    }

    [Fact]
    public async Task Run_Returns_Result_And_Propagates_Exceptions()
    {
        using var w = new SerialWorker("t");
        Assert.Equal(42, await w.Run(() => 42).WaitAsync(TimeSpan.FromSeconds(5)));
        var t = w.Run<int>(() => throw new InvalidOperationException("x"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => t.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Dispose_Lets_Queued_Work_Finish_And_Rejects_New_Work()
    {
        var w = new SerialWorker("t");
        int done = 0;
        for (int i = 0; i < 20; i++) w.Post(() => { Thread.Sleep(5); Interlocked.Increment(ref done); });
        w.Dispose();
        Assert.Equal(20, done);
        Assert.False(w.Post(() => done++));
        Assert.Equal(20, done);
    }
}

public class PlayerCommandQueueTests
{
    private sealed class FakePlayer
    {
        public readonly List<string> Log = new();
        public string? Media;
        public bool Disposed;
        public void Do(string entry) { lock (Log) Log.Add(entry); }
    }

    [Fact]
    public void Old_Stop_Cannot_Stop_Newly_Opened_Media()
    {
        // User opens A, goes back (Stop), and immediately opens B: B must end up playing.
        using var q = new PlayerCommandQueue<FakePlayer>("t");
        var p = new FakePlayer();
        q.Attach(p);
        q.Post(pl => { Thread.Sleep(60); pl.Media = "A"; pl.Do("open A"); });   // slow native open
        q.Post(pl => { pl.Media = null; pl.Do("stop"); });
        q.Post(pl => { pl.Media = "B"; pl.Do("open B"); });
        Assert.True(q.Drain(TimeSpan.FromSeconds(5)));
        Assert.Equal(new[] { "open A", "stop", "open B" }, p.Log);
        Assert.Equal("B", p.Media);
    }

    [Fact]
    public void Operations_For_A_Replaced_Player_Are_Dropped_But_Teardown_Runs_After_Running_Work()
    {
        using var q = new PlayerCommandQueue<FakePlayer>("t");
        var oldP = new FakePlayer();
        q.Attach(oldP);
        using var started = new ManualResetEventSlim();
        q.Post(pl => { started.Set(); Thread.Sleep(60); pl.Do("slow op"); });
        q.Post(pl => pl.Do("should be dropped"));      // queued for the old player, not started yet
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));   // the first operation is now running

        var detached = q.Detach();
        Assert.Same(oldP, detached);
        q.Teardown(oldP, pl => { pl.Do("teardown"); pl.Disposed = true; });

        var newP = new FakePlayer();
        q.Attach(newP);
        q.Post(pl => pl.Do("new op"));
        Assert.True(q.Drain(TimeSpan.FromSeconds(5)));

        Assert.Equal(new[] { "slow op", "teardown" }, oldP.Log);
        Assert.True(oldP.Disposed);
        Assert.Equal(new[] { "new op" }, newP.Log);
    }

    [Fact]
    public async Task No_Player_Means_Nothing_Is_Queued()
    {
        using var q = new PlayerCommandQueue<FakePlayer>("t");
        Assert.False(q.Post(_ => { }));
        Assert.Equal(7, await q.Run(_ => 1, 7));
    }

    [Fact]
    public async Task Run_Returns_Fallback_When_Player_Was_Replaced_Before_It_Executed()
    {
        using var q = new PlayerCommandQueue<FakePlayer>("t");
        q.Attach(new FakePlayer());
        q.Post(_ => Thread.Sleep(80));                      // keeps the worker busy
        var result = q.Run(_ => 1, -1);                     // waits behind the slow operation
        q.Detach();
        Assert.Equal(-1, await result.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Rapid_Open_Stop_Sequences_Always_End_In_The_Last_State()
    {
        using var q = new PlayerCommandQueue<FakePlayer>("t");
        var p = new FakePlayer();
        q.Attach(p);
        for (int i = 0; i < 200; i++)
        {
            string name = "V" + i;
            q.Post(pl => pl.Media = name);
            if (i % 3 == 0) q.Post(pl => pl.Media = null);   // a Stop between some opens
        }
        q.Post(pl => pl.Media = "FINAL");
        Assert.True(q.Drain(TimeSpan.FromSeconds(10)));
        Assert.Equal("FINAL", p.Media);
    }
}

public class LoadSequencerTests
{
    [Fact]
    public void Newer_Request_Invalidates_Older_Ones()
    {
        var s = new LoadSequencer();
        int a = s.Begin();
        int b = s.Begin();
        Assert.False(s.IsCurrent(a));
        Assert.True(s.IsCurrent(b));
    }

    [Fact]
    public void Invalidate_Makes_Every_Pending_Load_Stale()
    {
        var s = new LoadSequencer();
        int a = s.Begin();
        s.Invalidate();
        Assert.False(s.IsCurrent(a));
    }

    [Fact]
    public async Task Slow_Valid_Load_Cannot_Override_A_Newer_Missing_File_Request()
    {
        // Mirrors PlayerViewModel.LoadCurrentAsync: Begin() first, check IsCurrent after every await.
        var s = new LoadSequencer();
        var applied = new List<string>();

        async Task Load(string name, int delayMs, bool exists)
        {
            int token = s.Begin();
            if (!exists) { applied.Add("error:" + name); return; }
            await Task.Delay(delayMs);                       // database lookup
            if (!s.IsCurrent(token)) return;
            applied.Add("play:" + name);
        }

        var slow = Load("valid.mkv", 80, true);
        await Task.Delay(10);
        await Load("missing.mkv", 0, false);                 // newer request that fails
        await slow;

        Assert.Equal(new[] { "error:missing.mkv" }, applied);
    }

    [Fact]
    public async Task Only_The_Last_Of_Many_Rapid_Loads_Is_Applied()
    {
        var s = new LoadSequencer();
        var applied = new List<int>();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new List<Task>();
        for (int i = 0; i < 10; i++)
        {
            int n = i;
            int token = s.Begin();
            tasks.Add(Task.Run(async () =>
            {
                await ready.Task;
                if (s.IsCurrent(token)) lock (applied) applied.Add(n);
            }));
        }
        ready.SetResult();
        await Task.WhenAll(tasks);
        Assert.Single(applied);
        Assert.Equal(9, applied[0]);
    }
}

public class DisplayStateTests
{
    [Fact]
    public void Aspect_And_Crop_Are_Mutually_Exclusive()
    {
        var d = new DisplayState();
        d.SetAspect("16:9");
        Assert.Equal("16:9", d.AspectPreset);
        d.SetCrop("4:3");
        Assert.Equal("Default", d.AspectPreset);
        Assert.Equal("4:3", d.CropPreset);
        d.SetAspect("21:9");
        Assert.Equal("None", d.CropPreset);
        Assert.Equal("21:9", d.AspectPreset);
    }

    [Fact]
    public void Choosing_A_Preset_Switches_To_Fit()
    {
        var d = new DisplayState(DisplayMode.Original);
        d.SetAspect("4:3");
        Assert.Equal(DisplayMode.Fit, d.Mode);
        d.SetMode(DisplayMode.Fill);
        d.SetCrop("16:9");
        Assert.Equal(DisplayMode.Fit, d.Mode);
    }

    [Fact]
    public void Leaving_Fit_Clears_Presets()
    {
        var d = new DisplayState();
        d.SetAspect("16:9");
        d.SetMode(DisplayMode.Fill);
        Assert.Equal("Default", d.AspectPreset);
        Assert.Equal("None", d.CropPreset);
        var plan = d.ToPlan(1920, 1080, 1000, 800);
        Assert.Null(plan.AspectRatio);
    }

    [Fact]
    public void Staying_In_Fit_Keeps_The_Preset()
    {
        var d = new DisplayState();
        d.SetCrop("21:9");
        d.SetMode(DisplayMode.Fit);
        Assert.Equal("21:9", d.CropPreset);
    }

    [Fact]
    public void Stretch_Resets_And_Blocks_Zoom()
    {
        var d = new DisplayState();
        Assert.True(d.ZoomBy(1.5));
        d.SetMode(DisplayMode.Stretch);
        Assert.Equal(1.0, d.Zoom);
        Assert.False(d.ZoomBy(1.5));
        Assert.Equal(1.0, d.Zoom);
    }

    [Fact]
    public void Zoom_Is_Clamped_And_Resettable()
    {
        var d = new DisplayState();
        for (int i = 0; i < 100; i++) d.ZoomBy(1.5);
        Assert.Equal(DisplayMath.MaxZoom, d.Zoom);
        for (int i = 0; i < 200; i++) d.ZoomBy(0.5);
        Assert.Equal(DisplayMath.MinZoom, d.Zoom);
        d.ResetZoom();
        Assert.Equal(1.0, d.Zoom);
    }

    [Fact]
    public void Rotation_Cycles_And_Swaps_Video_Dimensions_For_Layout()
    {
        var d = new DisplayState();
        Assert.Equal(90, d.Rotate());
        Assert.Equal(180, d.Rotate());
        Assert.Equal(270, d.Rotate());
        Assert.Equal(0, d.Rotate());
        d.Rotate();                                   // 90: a 1920x1080 video is laid out as 1080x1920
        d.SetMode(DisplayMode.Original);
        Assert.Equal(1.0f, d.ToPlan(1920, 1080, 800, 600).Scale);
        d.SetMode(DisplayMode.Fill);
        Assert.Equal("4:3", d.ToPlan(1920, 1080, 800, 600).CropGeometry);
    }

    [Fact]
    public void Repeated_Mode_Switching_Never_Leaves_Conflicting_State()
    {
        var d = new DisplayState();
        var modes = new[] { DisplayMode.Fit, DisplayMode.Fill, DisplayMode.Stretch, DisplayMode.Original };
        var rnd = new Random(1234);
        for (int i = 0; i < 500; i++)
        {
            switch (rnd.Next(6))
            {
                case 0: d.SetMode(modes[rnd.Next(4)]); break;
                case 1: d.SetAspect(DisplayMath.AspectPresets[rnd.Next(DisplayMath.AspectPresets.Length)]); break;
                case 2: d.SetCrop(DisplayMath.CropPresets[rnd.Next(DisplayMath.CropPresets.Length)]); break;
                case 3: d.ZoomBy(rnd.NextDouble() + 0.5); break;
                case 4: d.Rotate(); break;
                default: d.ResetZoom(); break;
            }
            // invariants
            Assert.True(d.AspectPreset == "Default" || d.CropPreset == "None", "aspect and crop active together");
            if (d.Mode != DisplayMode.Fit) Assert.True(d.AspectPreset == "Default" && d.CropPreset == "None", "preset outside Fit");
            if (d.Mode == DisplayMode.Stretch) Assert.Equal(1.0, d.Zoom);
            var plan = d.ToPlan(1920, 1080, 1280, 720);
            Assert.True(plan.AspectRatio == null || plan.CropGeometry == null || d.Mode == DisplayMode.Fill, "plan has both aspect and crop");
        }
    }

    [Fact]
    public void ResetAll_Restores_Defaults()
    {
        var d = new DisplayState();
        d.SetCrop("16:9"); d.ZoomBy(2); d.Rotate();
        d.ResetAll(DisplayMode.Fill);
        Assert.Equal(DisplayMode.Fill, d.Mode);
        Assert.Equal(1.0, d.Zoom);
        Assert.Equal(0, d.Rotation);
        Assert.Equal("None", d.CropPreset);
    }
}

public class DisplayMathPresetRuleTests
{
    [Fact]
    public void Crop_Takes_Precedence_When_Both_Are_Given()
    {
        var p = DisplayMath.Compute(DisplayMode.Fit, 1920, 1080, 800, 600, 1.0, "4:3", "21:9");
        Assert.Null(p.AspectRatio);
        Assert.Equal("21:9", p.CropGeometry);
    }

    [Fact]
    public void Original_Size_Ignores_Presets()
    {
        var p = DisplayMath.Compute(DisplayMode.Original, 1920, 1080, 800, 600, 1.0, "4:3", "21:9");
        Assert.Null(p.AspectRatio);
        Assert.Null(p.CropGeometry);
    }

    [Fact]
    public void Presets_Are_Ignored_Even_When_The_Video_Size_Is_Unknown_Outside_Fit()
    {
        var p = DisplayMath.Compute(DisplayMode.Fill, 0, 0, 800, 600, 1.0, "4:3", null);
        Assert.Null(p.AspectRatio);
    }
}

public class ExternalTrackFeedbackTests
{
    [Fact]
    public void Success_Message_Only_When_Engine_Added_It()
    {
        var srt = Path.Combine("x", "a.srt");
        var mka = Path.Combine("x", "a.mka");
        Assert.Equal("Subtitle loaded: a.srt", ExternalTrackFeedback.Subtitle(srt, true, true));
        Assert.Equal("Couldn't load that subtitle file", ExternalTrackFeedback.Subtitle(srt, true, false));
        Assert.Equal("Audio loaded: a.mka", ExternalTrackFeedback.Audio(mka, true, true));
        Assert.Equal("Couldn't load that audio file", ExternalTrackFeedback.Audio(mka, true, false));
    }

    [Fact]
    public void Missing_And_Unsupported_Files_Are_Reported_Accurately()
    {
        Assert.Equal("That subtitle file can't be found", ExternalTrackFeedback.Subtitle("a.srt", false, true));
        Assert.Equal("That file isn't a supported subtitle format", ExternalTrackFeedback.Subtitle("a.txt", true, true));
        Assert.Equal("That audio file can't be found", ExternalTrackFeedback.Audio("a.mp3", false, true));
        Assert.Equal("That file isn't a supported audio format", ExternalTrackFeedback.Audio("a.srt", true, true));
    }

    [Fact]
    public void Attempt_Rules()
    {
        Assert.True(ExternalTrackFeedback.CanAttemptSubtitle("a.ass", true));
        Assert.False(ExternalTrackFeedback.CanAttemptSubtitle("a.ass", false));
        Assert.False(ExternalTrackFeedback.CanAttemptSubtitle("a.mp3", true));
        Assert.True(ExternalTrackFeedback.CanAttemptAudio("a.flac", true));
        Assert.False(ExternalTrackFeedback.CanAttemptAudio("a.srt", true));
    }
}

public class DatabaseErrorClassifierTests
{
    [Theory]
    [InlineData(11, DatabaseFailure.Corruption)]
    [InlineData(26, DatabaseFailure.Corruption)]
    [InlineData(5, DatabaseFailure.Locked)]
    [InlineData(6, DatabaseFailure.Locked)]
    [InlineData(8, DatabaseFailure.Permission)]
    [InlineData(3, DatabaseFailure.Permission)]
    [InlineData(23, DatabaseFailure.Permission)]
    [InlineData(14, DatabaseFailure.IoError)]
    [InlineData(10, DatabaseFailure.IoError)]
    [InlineData(13, DatabaseFailure.IoError)]
    [InlineData(1, DatabaseFailure.Other)]
    [InlineData(19, DatabaseFailure.Other)]
    public void Maps_Result_Codes(int code, DatabaseFailure expected)
    {
        Assert.Equal(expected, DatabaseErrorClassifier.FromSqliteCode(code));
    }

    [Fact]
    public void Extended_Result_Codes_Use_Their_Primary_Code()
    {
        Assert.Equal(DatabaseFailure.Locked, DatabaseErrorClassifier.FromSqliteCode(517));    // SQLITE_BUSY_SNAPSHOT
        Assert.Equal(DatabaseFailure.IoError, DatabaseErrorClassifier.FromSqliteCode(778));   // SQLITE_IOERR_*
        Assert.Equal(DatabaseFailure.Corruption, DatabaseErrorClassifier.FromSqliteCode(267)); // SQLITE_CORRUPT_VTAB
    }

    [Fact]
    public void Only_Corruption_Justifies_Quarantine()
    {
        foreach (DatabaseFailure f in Enum.GetValues(typeof(DatabaseFailure)))
            Assert.Equal(f == DatabaseFailure.Corruption, DatabaseErrorClassifier.ShouldQuarantine(f));
    }

    [Fact]
    public void Every_Failure_Has_A_Distinct_Plain_Message()
    {
        var messages = new HashSet<string>();
        foreach (DatabaseFailure f in Enum.GetValues(typeof(DatabaseFailure)))
        {
            var m = DatabaseErrorClassifier.UserMessage(f);
            Assert.True(m.Length > 20);
            Assert.True(messages.Add(m), "duplicate message for " + f);
        }
        Assert.Contains("not changed", DatabaseErrorClassifier.UserMessage(DatabaseFailure.Permission));
    }
}

public class InstallerAssociationTests
{
    private static string? FindRepoRoot()
    {
        var env = Environment.GetEnvironmentVariable("VANTA_REPO_ROOT");
        if (!string.IsNullOrEmpty(env) && File.Exists(Path.Combine(env, "installer", "vanta.iss"))) return env;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "installer", "vanta.iss"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    private static List<(string Ext, string Task)> RegisteredExtensions()
    {
        var root = FindRepoRoot();
        Assert.NotNull(root);
        var rx = new System.Text.RegularExpressions.Regex(
            @"Subkey:\s*""Software\\Classes\\(\.[A-Za-z0-9]+)\\OpenWithProgids"".*?Tasks:\s*(\w+)");
        var result = new List<(string, string)>();
        foreach (var line in File.ReadAllLines(Path.Combine(root!, "installer", "vanta.iss")))
        {
            var m = rx.Match(line);
            if (m.Success) result.Add((m.Groups[1].Value.ToLowerInvariant(), m.Groups[2].Value));
        }
        return result;
    }

    [Fact]
    public void Every_Supported_Video_Extension_Is_Offered_Under_The_Video_Task()
    {
        var reg = RegisteredExtensions().Where(r => r.Task == "fileassoc").Select(r => r.Ext).ToHashSet();
        foreach (var e in MediaFileTypes.VideoExtensions) Assert.True(reg.Contains(e.ToLowerInvariant()), "missing video association " + e);
    }

    [Fact]
    public void Every_Supported_Audio_Extension_Is_Offered_Under_The_Audio_Task()
    {
        var reg = RegisteredExtensions().Where(r => r.Task == "audioassoc").Select(r => r.Ext).ToHashSet();
        foreach (var e in MediaFileTypes.AudioExtensions) Assert.True(reg.Contains(e.ToLowerInvariant()), "missing audio association " + e);
    }

    [Fact]
    public void No_Unsupported_Extension_Is_Registered()
    {
        var supported = MediaFileTypes.VideoExtensions.Concat(MediaFileTypes.AudioExtensions).Select(e => e.ToLowerInvariant()).ToHashSet();
        foreach (var (ext, _) in RegisteredExtensions()) Assert.True(supported.Contains(ext), "unsupported extension registered: " + ext);
    }

    [Fact]
    public void Video_And_Audio_Tasks_Are_Not_Mixed()
    {
        foreach (var (ext, task) in RegisteredExtensions())
        {
            if (MediaFileTypes.IsAudio("x" + ext)) Assert.Equal("audioassoc", task);
            else Assert.Equal("fileassoc", task);
        }
    }

    [Fact]
    public void Installer_Does_Not_Delete_User_Data_And_Is_Per_User_By_Default()
    {
        var root = FindRepoRoot();
        Assert.NotNull(root);
        var text = File.ReadAllText(Path.Combine(root!, "installer", "vanta.iss"));
        Assert.False(text.Contains("[UninstallDelete]"), "uninstall must not delete anything extra");
        Assert.False(text.ToLowerInvariant().Contains("{localappdata}\\vantaplayer"), "installer must not touch the data folder");
        Assert.Contains("PrivilegesRequired=lowest", text);
        Assert.Contains("VantaPlayer.exe", text);
        Assert.Contains("\"%1\"", text);
    }
}
