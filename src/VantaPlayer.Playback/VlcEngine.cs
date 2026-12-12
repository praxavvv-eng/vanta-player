using System.Globalization;
using LibVLCSharp.Shared;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Models;
using VantaPlayer.Core.Services;

namespace VantaPlayer.Playback;

/// <summary>
/// Thin wrapper around LibVLC. All public methods are meant to be called from the UI thread.
/// Events are raised on LibVLC's own threads, so subscribers must marshal to the UI thread
/// and must not call back into LibVLC from inside the handler.
/// </summary>
public sealed class VlcEngine : IDisposable
{
    private static bool _coreInitialized;

    private LibVLC? _libVlc;
    private MediaPlayer? _player;
    private Equalizer? _equalizer;
    private string _signature = "";
    private EngineOpenOptions _lastOpen = new(DecodingMode.Auto);
    private bool _disposed;

    public MediaPlayer? MediaPlayer => _player;
    public bool IsInitialized => _player != null;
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

    private readonly object _initLock = new();

    /// <summary>Creates the native engine. Safe to call from any thread; later callers wait for the first one.</summary>
    public bool Initialize(EngineConfig config)
    {
        lock (_initLock)
        {
            if (_player != null) return true;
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
        _libVlc = CreateLibVlc(config.BuildOptions());
        _player = new MediaPlayer(_libVlc);
        _signature = config.Signature;
        WireEvents(_player);
        Log.Info("Playback engine ready (" + _libVlc.Version + ")");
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

    public bool NeedsRecreate(EngineConfig config) => _player != null && config.Signature != _signature;

    /// <summary>Rebuilds the native player so new subtitle-appearance options take effect.</summary>
    public void Recreate(EngineConfig config)
    {
        if (_disposed) return;
        var oldPlayer = _player;
        var oldLib = _libVlc;
        var oldEq = _equalizer;
        _player = null;
        _libVlc = null;
        _equalizer = null;
        DisposeNative(oldPlayer, oldLib, oldEq);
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

    private void WireEvents(MediaPlayer p)
    {
        p.Opening += (_, _) => SetState(PlaybackState.Opening);
        p.Playing += (_, _) => SetState(PlaybackState.Playing);
        p.Paused += (_, _) => SetState(PlaybackState.Paused);
        p.Stopped += (_, _) => SetState(PlaybackState.Stopped);
        p.EndReached += (_, _) =>
        {
            SetState(PlaybackState.Ended);
            EndReached?.Invoke();
        };
        p.EncounteredError += (_, _) =>
        {
            SetState(PlaybackState.Error);
            ErrorOccurred?.Invoke(FriendlyErrors.CantPlay);
        };
        p.TimeChanged += (_, e) => TimeChanged?.Invoke(e.Time);
        p.LengthChanged += (_, e) => LengthChanged?.Invoke(e.Length);
        p.Buffering += (_, e) => Buffering?.Invoke(e.Cache);
        p.ESAdded += (_, _) => TracksMayHaveChanged?.Invoke();
        p.ESDeleted += (_, _) => TracksMayHaveChanged?.Invoke();
        p.ESSelected += (_, _) => TracksMayHaveChanged?.Invoke();
    }

    private void SetState(PlaybackState s)
    {
        State = s;
        StateChanged?.Invoke(s);
    }

    // ------------------------------------------------------------------ opening and transport

    public bool Open(string path, long startMs, EngineOpenOptions options)
    {
        if (_player == null || _libVlc == null) return false;
        _lastOpen = options;
        CurrentPath = path;
        try
        {
            using var media = new Media(_libVlc, path, FromType.FromPath);
            if (startMs > 1000)
                media.AddOption(":start-time=" + (startMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture));
            if (options.DisableVlcSubtitleAutodetect) media.AddOption(":no-sub-autodetect-file");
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
            SetState(PlaybackState.Opening);
            return _player.Play(media);
        }
        catch (Exception ex)
        {
            Log.Error("Opening media failed: " + path, ex);
            SetState(PlaybackState.Error);
            ErrorOccurred?.Invoke(FriendlyErrors.ForOpen(path, ex));
            return false;
        }
    }

    /// <summary>Reopens the current file at the given position with a new rotation.</summary>
    public bool Reopen(long startMs, int rotation)
    {
        if (CurrentPath == null) return false;
        return Open(CurrentPath, startMs, _lastOpen with { Rotation = rotation });
    }

    public void Pause() => _player?.SetPause(true);

    public void Resume()
    {
        if (_player == null) return;
        if (State == PlaybackState.Paused) _player.SetPause(false);
        else _player.Play();
    }

    /// <summary>Stops playback without blocking the UI thread.</summary>
    public void Stop()
    {
        var p = _player;
        if (p == null) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { p.Stop(); }
            catch (Exception ex) { Log.Warn("Stop failed", ex); }
        });
    }

    public long TimeMs
    {
        get => _player?.Time ?? 0;
        set { if (_player != null) _player.Time = Math.Max(0, value); }
    }

    public long LengthMs => _player?.Length ?? 0;

    public float Rate => _player?.Rate ?? 1f;
    public void SetRate(float rate) => _player?.SetRate(rate);

    public int Volume
    {
        get => _player?.Volume ?? 0;
        set { if (_player != null) _player.Volume = Math.Clamp(value, 0, 100); }
    }

    public bool Muted
    {
        get => _player?.Mute ?? false;
        set { if (_player != null) _player.Mute = value; }
    }

    public void NextFrame() => _player?.NextFrame();

    public bool Snapshot(string path)
    {
        try { return _player?.TakeSnapshot(0, path, 0, 0) ?? false; }
        catch (Exception ex) { Log.Warn("Snapshot failed", ex); return false; }
    }

    // ------------------------------------------------------------------ tracks

    public int CurrentSubtitleId => _player?.Spu ?? -1;
    public int CurrentAudioId => _player?.AudioTrack ?? -1;

    public List<TrackInfo> GetSubtitleTracks()
    {
        var list = new List<TrackInfo>();
        try
        {
            var descriptions = _player?.SpuDescription;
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
            var descriptions = _player?.AudioTrackDescription;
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

    public void SetSubtitle(int id) => _player?.SetSpu(id);
    public void SetAudioTrack(int id) => _player?.SetAudioTrack(id);

    public bool AddSubtitleFile(string path, bool select)
        => _player?.AddSlave(MediaSlaveType.Subtitle, new Uri(path).AbsoluteUri, select) ?? false;

    public bool AddAudioFile(string path, bool select)
        => _player?.AddSlave(MediaSlaveType.Audio, new Uri(path).AbsoluteUri, select) ?? false;

    public void SetSubtitleDelayMs(int ms) => _player?.SetSpuDelay(ms * 1000L);
    public void SetAudioDelayMs(int ms) => _player?.SetAudioDelay(ms * 1000L);

    // ------------------------------------------------------------------ video

    /// <summary>Native video size (width adjusted for non-square pixels); (0,0) when unknown.</summary>
    public (int Width, int Height) GetVideoSize()
    {
        try
        {
            var media = _player?.Media;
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
        var p = _player;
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
            var devices = _player?.AudioOutputDeviceEnum;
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
        try { _player?.SetOutputDevice(id); }
        catch (Exception ex) { Log.Warn("Selecting audio device failed", ex); }
    }

    public static List<string> EqualizerPresetNames()
    {
        var names = new List<string>();
        try
        {
            uint count = Equalizer.PresetCount;
            for (uint i = 0; i < count; i++) names.Add(Equalizer.PresetName(i) ?? ("Preset " + i));
        }
        catch (Exception ex) { Log.Warn("Listing equalizer presets failed", ex); }
        return names;
    }

    /// <summary>-1 turns the equalizer off (a flat curve is applied).</summary>
    public void SetEqualizerPreset(int preset)
    {
        if (_player == null) return;
        try
        {
            var old = _equalizer;
            _equalizer = preset >= 0 ? new Equalizer((uint)preset) : new Equalizer();
            _player.SetEqualizer(_equalizer);
            old?.Dispose();
        }
        catch (Exception ex) { Log.Warn("Applying equalizer failed", ex); }
    }

    // ------------------------------------------------------------------ cleanup

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var p = _player;
        var l = _libVlc;
        var e = _equalizer;
        _player = null;
        _libVlc = null;
        _equalizer = null;
        DisposeNative(p, l, e);
    }

    private static void DisposeNative(MediaPlayer? player, LibVLC? lib, Equalizer? eq)
    {
        if (player == null && lib == null) return;
        // Native teardown can block; run it off the UI thread with a time limit so closing never hangs.
        var t = new Thread(() =>
        {
            try { player?.Stop(); } catch { }
            try { eq?.Dispose(); } catch { }
            try { player?.Dispose(); } catch { }
            try { lib?.Dispose(); } catch { }
        }) { IsBackground = true, Name = "VLC teardown" };
        t.Start();
        t.Join(3000);
    }
}
