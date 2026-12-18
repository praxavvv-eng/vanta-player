namespace VantaPlayer.Core.Models;

public enum PlaybackState { Idle, Opening, Buffering, Playing, Paused, Stopped, Ended, Error }

public enum DecodingMode { Auto, HardwareD3D11, HardwareDxva2, Software }

public enum DisplayMode { Fit, Fill, Stretch, Original }

public enum AnimationLevel { Full, Reduced, Off }

public enum ControlSize { Comfortable, Compact }

/// <summary>What a library entry contains. Stored in the database (0 = video, 1 = audio).</summary>
public enum MediaKind { Video = 0, Audio = 1 }

/// <summary>Which kinds of files a folder scan should return.</summary>
public enum MediaScope { Video, Audio, All }
