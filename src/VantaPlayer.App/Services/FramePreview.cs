using System.Runtime.InteropServices;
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

    public void Cancel(bool clear = false)
    {
        _pending?.Cancel();
        _pending = null;
        _bucket = -1;
        if (clear) { _path = null; _frames.Clear(); }
    }

    public async Task Request(string path, long time, Action<BitmapSource?> display)
    {
        long bucket = time / 1000;
        if (_path == path && bucket == _bucket) return;
        Cancel(_path != path);
        _path = path;
        _bucket = bucket;
        if (_frames.TryGetValue(bucket, out var hit)) { display(hit); return; }
        display(null);
        using var request = new CancellationTokenSource();
        _pending = request;
        var token = request.Token;
        try
        {
            await Task.Delay(165, token);
            await Decoder.WaitAsync(token);
            BitmapSource? image;
            try { image = await Task.Run(() => Decode(path, bucket, token), token); }
            finally { Decoder.Release(); }
            if (image == null || token.IsCancellationRequested) return;
            if (_frames.Count >= 32) _frames.Remove(_frames.Keys.First());
            _frames[bucket] = image;
            display(image);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Warn("Timeline image unavailable", ex); }
        finally { if (_pending == request) _pending = null; }
    }

    private static BitmapSource? Decode(string path, long second, CancellationToken cancel)
    {
        const int w = 176, h = 99, stride = w * 4;
        var buffer = Marshal.AllocHGlobal(stride * h);
        try
        {
            using var ready = new ManualResetEvent(false);
            using var lib = new LibVLC("--no-audio", "--no-spu", "--avcodec-hw=none", "--avcodec-threads=1", "--no-osd");
            using var media = new Media(lib, path, FromType.FromPath);
            media.AddOption(":no-sub-autodetect-file");
            media.AddOption(":start-time=" + second);
            using var player = new LibVLCSharp.Shared.MediaPlayer(lib);
            byte[]? pixels = null;
            player.SetVideoFormat("RV32", w, h, stride);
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
            try { WaitHandle.WaitAny(new[] { ready, cancel.WaitHandle }, 2200); }
            finally { player.Stop(); }
            if (cancel.IsCancellationRequested || pixels == null) return null;
            var bmp = BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,stride);
            bmp.Freeze();
            return bmp;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
