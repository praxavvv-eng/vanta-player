namespace VantaPlayer.Core.Services;
public enum Intent { Shortcut, Pointer, Navigate, Transport, Error, Pause, Audio, Menu }
public static class OverlayPolicy
{
    public static bool Reveal(Intent reason, bool fullscreen, bool nearEdge, bool anywhere, bool pressing) =>
        reason switch {
            Intent.Shortcut => false,
            Intent.Pointer => !pressing && (!fullscreen || nearEdge || anywhere),
            Intent.Pause => !fullscreen,
            _ => true
        };
}
public sealed class SeekBurst
{
    long total, last;
    public void Reset() { last = total = 0; }
    public string Add(long delta, long now)
    {
        if (now - last > 750 || Math.Sign(total) != Math.Sign(delta)) total = 0;
        last = now;
        total += delta;
        return (total > 0 ? "+" : total < 0 ? "−" : "") + (Math.Abs(total)/1000d).ToString("0.#") + "s";
    }
}
