using System.Globalization;
using LibVLCSharp.Shared;
using VantaPlayer.Core.Concurrency;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;

namespace VantaPlayer.Playback;

/// <summary>
/// Thin wrapper around LibVLC. Public methods are called from the UI thread.
/// Every operation that can block inside native code (open, stop, pause/resume, seek, rate, add track, teardown) goes
/// through one ordered queue, so "stop the old video" can never run after "open the new one", and an old player is only
/// destroyed after everything queued for it has finished. Events are raised on LibVLC's own threads: subscribers must
/// marshal to the UI thread and must not call back into LibVLC from inside the handler.
/// </summary>
public sealed class VlcEngine : IDisposable
{
    private static bool _coreInitialized;

    private readonly PlayerCommandQueue<MediaPlayer> _queue = new("VLC playback");
    private readonly object _initLock = new();
    private LibVLC? _libVlc;
    private Equalizer? _equalizer;
    private Action? _unwire;
    private string _signature = "";
    private EngineOpenOptions _lastOpen = new(DecodingMode.Auto);
    private int _openSerial, _seekSerial;
    private bool _disposed;

    public MediaPlayer? MediaPlayer => _queue.Current;
    public bool IsInitialized => _queue.Current != null;
    public string? InitError { get; private set; }
    public bool UsedFallbackOptions { get; private set; }
    public string? CurrentPath { get; private set; }
    public PlaybackState State { get; private set; } = PlaybackState.Idle;

    public event Action<PlaybackState>? StateChanged;
    public event Action<long>? TimeChanged;
    public event Action<long>? LengthChanged;
    public event Action<float>? Buffering;
    public event Action? EndReached;
    public event Action? TracksMayHaveChanged;
    public event Action<string>? ErrorOccurred;
    /// <summary>Raised after the native player was rebuilt; the video surface must be re-attached.</summary>
    public event Action? PlayerRecreated;

    // ------------------------------------------------------------------ lifecycle

    /// <summary>Creates the native engine. Safe to call from any thread; later callers wait for the first one.</summary>
    public bool Initialize(EngineConfig config)
    {
        lock (_initLock)
        {
            if (_disposed) return false;
            if (IsInitialized) return true;
            try
            {
                EnsureCoreInitialized();
                CreatePlayer(config);
                InitError = null;
                return true;
            }
            catch (Exception ex)
            {
                InitError = ex.Message;
                Log.Error("LibVLC failed to initialize", ex);
                return false;
            }
        }
    }

    /// <summary>Starts loading the engine in the background so the first video opens quickly.</summary>
    public Task<bool> InitializeAsync(EngineConfig config) => Task.Run(() => Initialize(config));

    private static void EnsureCoreInitialized()
    {
        if (_coreInitialized) return;
        var dir = Path.Combine(AppContext.BaseDirectory, "libvlc", Environment.Is64BitProcess ? "win-x64" : "win-x86");
        if (Directory.Exists(dir))
        {
            Log.Info("Loading LibVLC from " + dir);
            LibVLCSharp.Shared.Core.Initialize(dir); // fully qualified: "Core" alone would resolve to the VantaPlayer.Core namespace
        }
        else
        {
            Log.Warn("Bundled libvlc folder not found at " + dir + "; trying default search");
            LibVLCSharp.Shared.Core.Initialize();
        }
        _coreInitialized = true;
    }

    private void CreatePlayer(EngineConfig config)
    {
        var lib = CreateLibVlc(config.BuildOptions());
        var player = new MediaPlayer(lib);
        _libVlc = lib;
        _signature = config.Signature;
        _queue.Attach(player);
        Log.Info("Playback engine ready (" + lib.Version + ")");
    }

    private LibVLC CreateLibVlc(string[] options)
    {
        UsedFallbackOptions = false;
        try
        {
            return new LibVLC(options);
        }
        catch (Exception ex)
        {
            Log.Warn("LibVLC rejected the full option set; retrying with minimal options", ex);
            UsedFallbackOptions = true;
        }
        try
        {
            return new LibVLC("--no-video-title-show", "--no-osd");
        }
        catch (Exception ex)
        {
            Log.Warn("LibVLC rejected minimal options; using defaults", ex);
        }
        return new LibVLC();
    }

    public bool NeedsRecreate(EngineConfig config) => IsInitialized && config.Signature != _signature;

    /// <summary>
    /// Rebuilds the native player so new subtitle-appearance options take effect. The old player's handlers are removed
    /// first, and it is destroyed on the playback queue after every operation already queued for it.
    /// </summary>
    public async Task<bool> ReplaceRendererAsync(EngineConfig config, Func<bool> current, Action<bool> attach)
    {
        // Prepare without interrupting the old session. Commit on the caller's UI context.
        var pair = await Task.Run(() =>
        {
            var lib = CreateLibVlc(config.BuildOptions());
            try { return (lib, player: new MediaPlayer(lib)); }
            catch { lib.Dispose(); throw; }
        });
        if (_disposed || !current())
        {
            await Task.Run(() => { pair.player.Dispose(); pair.lib.Dispose(); });
            return false;
        }
        attach(false);
        Interlocked.Increment(ref _openSerial);
        DetachAndTearDownCurrent();
        _libVlc = pair.lib;
        _signature = config.Signature;
        _queue.Attach(pair.player);
        SetState(PlaybackState.Idle);
        attach(true);
        PlayerRecreated?.Invoke();
        return true;
    }

    public void Recreate(EngineConfig config)
    {
        lock (_initLock)
        {
            if (_disposed) return;
            DetachAndTearDownCurrent();
            try
            {
                CreatePlayer(config);
                SetState(PlaybackState.Idle);
                PlayerRecreated?.Invoke();
            }
            catch (Exception ex)
            {
                InitError = ex.Message;
                Log.Error("Rebuilding the playback engine failed", ex);
            }
        }
    }

    private void DetachAndTearDownCurrent()
    {
        // Detach invalidates Live() immediately. Only the serial worker touches the subscriptions.
        var oldPlayer = _queue.Detach(); // from now on, queued work for the old player is dropped
        var oldLib = _libVlc;
        var oldEq = _equalizer;
        _libVlc = null;
        _equalizer = null;
        if (oldPlayer == null) { try { oldLib?.Dispose(); } catch { } return; }
        _queue.Teardown(oldPlayer, p =>
        {
            try { _unwire?.Invoke(); }
            catch (Exception ex) { Log.Warn("Removing old playback handlers failed", ex); }
            _unwire = null;
            try { p.Stop(); } catch (Exception ex) { Log.Warn("Stopping the old player failed", ex); }
            try { oldEq?.Dispose(); } catch { }
            try { p.Dispose(); } catch (Exception ex) { Log.Warn("Disposing the old player failed", ex); }
            try { oldLib?.Dispose(); } catch (Exception ex) { Log.Warn("Disposing the old LibVLC failed", ex); }
        });
    }

    /// <summary>Subscribes to the player's events; the returned action unsubscribes them again.</summary>
    public int Session => Volatile.Read(ref _openSerial);
    private int _rateSerial;
    private Action WireEvents(MediaPlayer p, int session)
    {
        // Some demuxers emit Playing, EndReached, Stopped for malformed input
        // without ever reporting a duration or advancing the media clock.
        int hasTimeline = 0;
        bool Live() => session == Session && ReferenceEquals(p, _queue.Current);   // ignore anything from a replaced player

        EventHandler<EventArgs> opening = (_, _) => { if (Live()) SetState(PlaybackState.Opening); };
        EventHandler<EventArgs> playing = (_, _) => { if (Live()) SetState(PlaybackState.Playing); };
        EventHandler<EventArgs> paused = (_, _) => { if (Live()) SetState(PlaybackState.Paused); };
        EventHandler<EventArgs> stopped = (_, _) => { if (Live()) SetState(PlaybackState.Stopped); };
        EventHandler<EventArgs> ended = (_, _) =>
        {
            if (!Live()) return;
            if (Volatile.Read(ref hasTimeline) == 0)
            {
                Fail(FriendlyErrors.CantPlay);
                return;
            }
            SetState(PlaybackState.Ended);
            EndReached?.Invoke();
        };
        EventHandler<EventArgs> failed = (_, _) =>
        {
            if (!Live()) return;
            SetState(PlaybackState.Error);
            ErrorOccurred?.Invoke(FriendlyErrors.CantPlay);
        };
        EventHandler<MediaPlayerTimeChangedEventArgs> time = (_, e) =>
        {
            if (!Live()) return;
            if (e.Time > 0) Volatile.Write(ref hasTimeline, 1);
            TimeChanged?.Invoke(e.Time);
        };
        EventHandler<MediaPlayerLengthChangedEventArgs> length = (_, e) =>
        {
            if (!Live()) return;
            if (e.Length > 0) Volatile.Write(ref hasTimeline, 1);
            LengthChanged?.Invoke(e.Length);
        };
        EventHandler<MediaPlayerBufferingEventArgs> buffering = (_, e) => { if (Live()) Buffering?.Invoke(e.Cache); };
        EventHandler<EventArgs> tracks = (_, _) => { if (Live()) TracksMayHaveChanged?.Invoke(); };

        p.Opening += opening;
        p.Playing += playing;
        p.Paused += paused;
        p.Stopped += stopped;
        p.EndReached += ended;
        p.EncounteredError += failed;
        p.TimeChanged += time;
        p.LengthChanged += length;
        p.Buffering += buffering;
        p.ESAdded += tracks;
        p.ESDeleted += tracks;
        p.ESSelected += tracks;

        return () =>
        {
            p.Opening -= opening;
            p.Playing -= playing;
            p.Paused -= paused;
            p.Stopped -= stopped;
            p.EndReached -= ended;
            p.EncounteredError -= failed;
            p.TimeChanged -= time;
            p.LengthChanged -= length;
            p.Buffering -= buffering;
            p.ESAdded -= tracks;
            p.ESDeleted -= tracks;
            p.ESSelected -= tracks;
        };
    }

    private void SetState(PlaybackState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }

    // ------------------------------------------------------------------ opening and transport

    /// <summary>
    /// Starts playing a file. Returns false only when there is no engine; a file that fails to open is reported
    /// through <see cref="ErrorOccurred"/>. The native work happens on the playback queue, never on the UI thread.
    /// </summary>
    public bool Open(string path, long startMs, EngineOpenOptions options)
    {
        var lib = _libVlc;
        if (lib == null || !IsInitialized) return false;
        _lastOpen = options;
        CurrentPath = path;
        int serial = Interlocked.Increment(ref _openSerial);
        SetState(PlaybackState.Opening);

        return _queue.Post(player =>
        {
            try
            {
                if (serial != Volatile.Read(ref _openSerial)) return;
                // Drain callbacks from the prior media before admitting the next session.
                _unwire?.Invoke();
                _unwire = null;
                player.Stop();
                if (serial != Session || !ReferenceEquals(player, _queue.Current)) return;
                _unwire = WireEvents(player, serial);
                using var media = new Media(lib, path, FromType.FromPath);
                if (options.SubtitlePercent > 0)
                    media.AddOption(":freetype-rel-fontsize=" + Math.Clamp((int)Math.Round(1600d / options.SubtitlePercent), 4, 40));
                if (startMs > 0)
                    media.AddOption(":start-time=" + (startMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture));
                if (options.DisableVlcSubtitleAutodetect) media.AddOption(":no-sub-autodetect-file");
                if (options.AudioOnly)
                {
                    media.AddOption(":no-video");   // no picture is created for audio files
                }
                else
                {
                    switch (options.Decoding)
                    {
                        case DecodingMode.Auto: media.AddOption(":avcodec-hw=any"); break;
                        case DecodingMode.HardwareD3D11: media.AddOption(":avcodec-hw=d3d11va"); break;
                        case DecodingMode.HardwareDxva2: media.AddOption(":avcodec-hw=dxva2"); break;
                        case DecodingMode.Software: media.AddOption(":avcodec-hw=none"); break;
                    }
                    if (options.Rotation != 0)
                    {
                        media.AddOption(":video-filter=transform");
                        media.AddOption(":transform-type=" + options.Rotation.ToString(CultureInfo.InvariantCulture));
                    }
                }
                if (!player.Play(media) && serial == Volatile.Read(ref _openSerial))
                    Fail(FriendlyErrors.ForOpen(path));
            }
            catch (Exception ex)
            {
                Log.Error("Opening media failed: " + path, ex);
                if (serial == Volatile.Read(ref _openSerial)) Fail(FriendlyErrors.ForOpen(path, ex));
            }
        });
    }

    private void Fail(string message)
    {
        SetState(PlaybackState.Error);
        ErrorOccurred?.Invoke(message);
    }

    /// <summary>Reopens the current file at the given position with a new rotation.</summary>
    public bool Reopen(long startMs, int rotation)
    {
        if (CurrentPath == null) return false;
        return Open(CurrentPath, startMs, _lastOpen with { Rotation = rotation });
    }

    public void Pause() => _queue.Post(p => p.SetPause(true));

    public void Resume()
    {
        bool wasPaused = State == PlaybackState.Paused;
        _queue.Post(p =>
        {
            if (wasPaused) p.SetPause(false);
            else p.Play();
        });
    }

    /// <summary>Stops playback. Ordered with every other operation, so it can only affect what was playing when it was requested.</summary>
    public void Stop() => _queue.Post(p => p.Stop());

    public long TimeMs
    {
        get => MediaPlayer?.Time ?? 0;
        set
        {
            long ms = Math.Max(0, value);
            int serial = Volatile.Read(ref _openSerial);
            int seek = Interlocked.Increment(ref _seekSerial);
            _queue.Post(p =>
            {
                if (serial == Volatile.Read(ref _openSerial) && seek == Volatile.Read(ref _seekSerial) && p.IsSeekable) p.Time = ms;
            });
        }
    }

    public long LengthMs => MediaPlayer?.Length ?? 0;

    public float Rate => MediaPlayer?.Rate ?? 1f;
    public void SetRate(float rate, Action<bool>? completed = null)
    {
        int serial = Volatile.Read(ref _openSerial);
        int request = Interlocked.Increment(ref _rateSerial);
        if (!_queue.Post(p =>
        {
            if (serial != Session || request != Volatile.Read(ref _rateSerial)) return;
            bool accepted = false;
            try { accepted = p.SetRate(rate) == 0 && Math.Abs(p.Rate - rate) < 0.01f; }
            finally { completed?.Invoke(accepted); }
        })) completed?.Invoke(false);
    }

    public int Volume
    {
        get => MediaPlayer?.Volume ?? 0;
        set { var p = MediaPlayer; if (p != null) p.Volume = Math.Clamp(value, 0, 100); }
    }

    public bool Muted
    {
        get => MediaPlayer?.Mute ?? false;
        set { var p = MediaPlayer; if (p != null) p.Mute = value; }
    }

    public void NextFrame() => _queue.Post(p => p.NextFrame());

    // A background caption capture must finish before teardown can release the native player.
    public Task<bool> CaptureCoverAsync(string path, int session) =>
        _queue.Run(p => session == Session && p.TakeSnapshot(0, path, 1280, 0), false);

    public bool Snapshot(string path)
    {
        try { return MediaPlayer?.TakeSnapshot(0, path, 0, 0) ?? false; }
        catch (Exception ex) { Log.Warn("Snapshot failed", ex); return false; }
    }

    // ------------------------------------------------------------------ tracks

    public int CurrentSubtitleId => MediaPlayer?.Spu ?? -1;
    public int CurrentAudioId => MediaPlayer?.AudioTrack ?? -1;

    public List<TrackInfo> GetSubtitleTracks()
    {
        var list = new List<TrackInfo>();
        try
        {
            var descriptions = MediaPlayer?.SpuDescription;
            if (descriptions == null) return list;
            int ordinal = 0;
            foreach (var d in descriptions)
            {
                bool off = d.Id == -1;
                if (!off) ordinal++;
                list.Add(new TrackInfo(d.Id, TrackNameFormatter.Friendly(d.Name, ordinal, "Subtitle"), off));
            }
        }
        catch (Exception ex) { Log.Warn("Reading subtitle tracks failed", ex); }
        return list;
    }

    public List<TrackInfo> GetAudioTracks()
    {
        var list = new List<TrackInfo>();
        try
        {
            var descriptions = MediaPlayer?.AudioTrackDescription;
            if (descriptions == null) return list;
            int ordinal = 0;
            foreach (var d in descriptions)
            {
                bool off = d.Id == -1;
                if (!off) ordinal++;
                list.Add(new TrackInfo(d.Id, TrackNameFormatter.Friendly(d.Name, ordinal, "Audio"), off));
            }
        }
        catch (Exception ex) { Log.Warn("Reading audio tracks failed", ex); }
        return list;
    }

    public void SetSubtitle(int id) => _queue.Post(p => p.SetSpu(id));
    public void SetAudioTrack(int id) => _queue.Post(p => p.SetAudioTrack(id));

    /// <summary>Attaches an external subtitle file. The task result is true only when LibVLC actually accepted it.</summary>
    public Task<bool> AddSubtitleFileAsync(string path, bool select)
        => _queue.Run(p => SafeAddSlave(p, MediaSlaveType.Subtitle, path, select), false);

    /// <summary>Attaches an external audio file to the playing video. The task result is true only when LibVLC accepted it.</summary>
    public Task<bool> AddAudioFileAsync(string path, bool select)
        => _queue.Run(p => SafeAddSlave(p, MediaSlaveType.Audio, path, select), false);

    private static bool SafeAddSlave(MediaPlayer p, MediaSlaveType type, string path, bool select)
    {
        try { return p.AddSlave(type, new Uri(path).AbsoluteUri, select); }
        catch (Exception ex)
        {
            Log.Warn("Adding an external track failed: " + path, ex);
            return false;
        }
    }

    public void SetSubtitleDelayMs(int ms) => _queue.Post(p => p.SetSpuDelay(ms * 1000L));
    public void SetAudioDelayMs(int ms) => _queue.Post(p => p.SetAudioDelay(ms * 1000L));

    // ------------------------------------------------------------------ video

    /// <summary>Native video size (width adjusted for non-square pixels); (0,0) when unknown or audio-only.</summary>
    public (int Width, int Height) GetVideoSize()
    {
        try
        {
            using var media = MediaPlayer?.Media;
            if (media == null) return (0, 0);
            foreach (var t in media.Tracks)
            {
                if (t.TrackType != TrackType.Video) continue;
                double w = t.Data.Video.Width;
                double h = t.Data.Video.Height;
                if (t.Data.Video.SarNum > 0 && t.Data.Video.SarDen > 0) w = w * t.Data.Video.SarNum / t.Data.Video.SarDen;
                return ((int)Math.Round(w), (int)Math.Round(h));
            }
        }
        catch (Exception ex) { Log.Warn("Reading video size failed", ex); }
        return (0, 0);
    }

    public void ApplyDisplay(DisplayPlan plan)
    {
        var p = MediaPlayer;
        if (p == null) return;
        try
        {
            p.AspectRatio = plan.AspectRatio;
            p.CropGeometry = plan.CropGeometry;
            p.Scale = plan.Scale;
        }
        catch (Exception ex) { Log.Warn("Applying display mode failed", ex); }
    }

    // ------------------------------------------------------------------ audio output

    public List<AudioDeviceInfo> GetAudioDevices()
    {
        var list = new List<AudioDeviceInfo>();
        try
        {
            var devices = MediaPlayer?.AudioOutputDeviceEnum;
            if (devices == null) return list;
            foreach (var d in devices)
                if (!string.IsNullOrEmpty(d.DeviceIdentifier))
                    list.Add(new AudioDeviceInfo(d.DeviceIdentifier!, d.Description ?? d.DeviceIdentifier!));
        }
        catch (Exception ex) { Log.Warn("Listing audio devices failed", ex); }
        return list;
    }

    public void SetAudioDevice(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        _queue.Post(p =>
        {
            try { p.SetOutputDevice(id); }
            catch (Exception ex) { Log.Warn("Selecting audio device failed", ex); }
        });
    }

    public static List<string> EqualizerPresetNames()
    {
        var names = new List<string>();
        try
        {
            using var catalog = new Equalizer();
            uint count = catalog.PresetCount;
            for (uint i = 0; i < count; i++) names.Add(catalog.PresetName(i) ?? ("Preset " + i));
        }
        catch (Exception ex) { Log.Warn("Listing equalizer presets failed", ex); }
        return names;
    }

    /// <summary>-1 turns the equalizer off (a flat curve is applied).</summary>
    public void SetEqualizerPreset(int preset)
    {
        var player = MediaPlayer;
        if (player == null) return;
        try
        {
            var old = _equalizer;
            _equalizer = preset >= 0 ? new Equalizer((uint)preset) : new Equalizer();
            player.SetEqualizer(_equalizer);
            old?.Dispose();
        }
        catch (Exception ex) { Log.Warn("Applying equalizer failed", ex); }
    }

    // ------------------------------------------------------------------ shutdown

    public void Dispose()
    {
        lock (_initLock)
        {
            if (_disposed) return;
            _disposed = true;
            DetachAndTearDownCurrent();
        }
        _queue.Dispose();   // lets the queued teardown finish (bounded wait), then ends the worker thread
    }
}
