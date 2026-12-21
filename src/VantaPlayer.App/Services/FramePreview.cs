using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibVLCSharp.Shared;
using VantaPlayer.Core.Diagnostics;

namespace VantaPlayer.Desktop.Services;

/// <summary>One disposable software decoder at a time. No sound, window, snapshots or shared playback state.</summary>
internal sealed class FramePreview
{
    private static readonly SemaphoreSlim Decoder = new(1);
    private readonly Dictionary<long, BitmapSource> _frames = new();
    private CancellationTokenSource? _pending;
    private string? _path;
    private long _bucket = -1;
    private readonly Queue<long> _order = new();
    private LibVLC? _lib;
    private LibVLCSharp.Shared.MediaPlayer? _player;
    private CancellationTokenSource? _idle;
    private DateTime _stamp;
    private string? _decoderPath;

    // Only touch native handles while holding Decoder. Stop immediately after one
    // frame, then reuse the stopped player during a burst of pointer movement.
    private async Task ReleaseAfter(int delay)
    {
        _idle?.Cancel();
        using var timer = new CancellationTokenSource();
        _idle = timer;
        try
        {
            await Task.Delay(delay, timer.Token);
            await Decoder.WaitAsync(timer.Token);
            try { await Task.Run(Release); }
            finally { Decoder.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn("Preview cleanup failed", ex); }
        finally { if (_idle == timer) _idle = null; }
    }

    private void Release()
    {
        _player?.Dispose();
        _player = null;
        _lib?.Dispose();
        _lib = null;
        _decoderPath = null;
    }

    public void Cancel(bool clear = false)
    {
        _pending?.Cancel();
        _pending = null;
        _bucket = -1;
        if (clear) { _path = null; _frames.Clear(); _order.Clear(); _ = ReleaseAfter(0); }
    }

    public async Task Request(string path, long time, Action<BitmapSource?> display, double aspect = 16d/9)
    {
        long bucket = time / 1000;
        if (_path == path && bucket == _bucket) return;
        Cancel(_path != path);
        _path = path;
        _bucket = bucket;
        if (_frames.TryGetValue(bucket, out var hit))
        {
            display(hit);
            return;
        }
        display(null);
        using var request = new CancellationTokenSource();
        _pending = request;
        var token = request.Token;
        try
        {
            await Task.Delay(85, token);
            _idle?.Cancel();
            await Decoder.WaitAsync(token);
            BitmapSource? image;
            try { image = await Task.Run(() => Decode(path, bucket, token, aspect), token); }
            finally { Decoder.Release(); }
            if (image == null || token.IsCancellationRequested) return;
            if (_stamp != _decodedStamp) { _frames.Clear(); _order.Clear(); _stamp = _decodedStamp; }
            if (_frames.Count >= 32) _frames.Remove(_order.Dequeue());
            _order.Enqueue(bucket);
            _frames[bucket] = image;
            display(image);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn("Timeline image unavailable", ex); }
        finally
        {
            if (_pending == request) _pending = null;
            if (_pending == null) _ = ReleaseAfter(_path == null ? 0 : 6000);
        }
    }

    private DateTime _decodedStamp;
    private BitmapSource? Decode(string path, long second, CancellationToken cancel, double aspect)
    {
        _decodedStamp = File.GetLastWriteTimeUtc(path);
        if (_decoderPath != path || _decodedStamp != _stamp) Release();
        _decoderPath = path;
        aspect = Math.Clamp(aspect, .25, 5);
        int w = (int)Math.Min(176, 99 * aspect), h = (int)Math.Min(99, 176 / aspect);
        int stride = (w * 4 + 31) & ~31;
        var buffer = Marshal.AllocHGlobal(stride * h);
        try
        {
            using var ready = new ManualResetEvent(false);
            var lib = _lib ??= new LibVLC("--no-audio", "--no-spu", "--avcodec-hw=none", "--avcodec-threads=1", "--no-osd");
            using var media = new Media(lib, path, FromType.FromPath);
            media.AddOption(":no-sub-autodetect-file");
            media.AddOption(":start-time=" + second);
            var player = _player ??= new LibVLCSharp.Shared.MediaPlayer(lib);
            byte[]? pixels = null;
            player.SetVideoFormat("RV32", (uint)w, (uint)h, (uint)stride);
            player.SetVideoCallbacks((_, planes) => { Marshal.WriteIntPtr(planes, buffer); return IntPtr.Zero; },
                null, (_, _) =>
                {
                    if (pixels != null || cancel.IsCancellationRequested) return;
                    var copy = new byte[stride * h];
                    Marshal.Copy(buffer, copy, 0, copy.Length);
                    pixels = copy;
                    ready.Set();
                });
            if (cancel.IsCancellationRequested || !player.Play(media)) return null;
            try { WaitHandle.WaitAny(new[] { ready, cancel.WaitHandle }, 1400); }
            finally { player.Stop(); }
            if (cancel.IsCancellationRequested || pixels == null) return null;
            var bmp = BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,stride);
            bmp.Freeze();
            return bmp;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
