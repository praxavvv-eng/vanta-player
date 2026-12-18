namespace VantaPlayer.Core.Services;

public sealed class Timeline
{
    public bool Dragging { get; private set; }
    private long duration, target, until;
    public bool Begin(long length, bool seekable)
    {
        if (length <= 0 || !seekable || Dragging) return false;
        duration = length;
        return Dragging = true;
    }
    public static long At(double x, double width, long length) =>
        width <= 0 || length <= 0 ? 0 : (long)Math.Round(Math.Clamp(x / width, 0, 1) * length);
    public long Preview(double x, double width) => At(x, width, duration);
    public long? Finish(double x, double width)
    {
        if (!Dragging) return null;
        Dragging = false;
        return Preview(x, width);
    }
    public void Reset() { Dragging = false; until = 0; }
    public void Commit(long ms, long now) { target = ms; until = now + 1200; }
    public bool Accept(long ms, long now)
    {
        if (Dragging || (now < until && Math.Abs(ms - target) > 1400)) return false;
        until = 0;
        return true;
    }
    public static bool Reveal(bool pressed, bool holding, double dx, double dy) =>
        !pressed && !holding && dx * dx + dy * dy >= 36;
}
