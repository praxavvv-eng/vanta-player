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
    public long? Pending { get; private set; }
    public long Confirmed { get; private set; }
    public int Revision { get; private set; }
    public static double RailX(double x, double width, double thumb = 10) =>
        width <= thumb ? 0 : Math.Clamp((x - thumb / 2) / (width - thumb), 0, 1) * width;
    public void Reset() { Dragging = false; Pending = null; Confirmed = 0; Revision++; }
    private long _started;
    private double _speed;
    public int Commit(long ms, long now, double speed = 0)
    {
        Pending = target = ms;
        _started = now;
        _speed = Math.Clamp(speed, 0, 4);
        until = now + (_speed == 0 ? 1800 : 2500);
        return ++Revision;
    }
    public bool Confirm(int revision, long native, long now)
    {
        if (revision != Revision || Dragging) return false;
        if (native < 0)
        {
            if (Pending != null && now >= until) Pending = null;
            return false;
        }
        if (Pending != null && now < until)
        {
            double advance = Math.Min(1200, Math.Max(0, now - _started) * _speed);
            if (native < target - 180 || native > target + 180 + advance) return false;
        }
        Pending = null;
        Confirmed = native;
        return true;
    }
    public bool Accept(long ms, long now) => Confirm(Revision, ms, now);
    public static bool Reveal(bool pressed, bool holding, double dx, double dy) =>
        !pressed && !holding && dx * dx + dy * dy >= 36;
}
