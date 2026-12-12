namespace VantaPlayer.Core.Models;

public enum PlaybackState { Idle, Opening, Buffering, Playing, Paused, Stopped, Ended, Error }

public enum DecodingMode { Auto, HardwareD3D11, HardwareDxva2, Software }

public enum DisplayMode { Fit, Fill, Stretch, Original }

public enum AnimationLevel { Full, Reduced, Off }

public enum ControlSize { Comfortable, Compact }
