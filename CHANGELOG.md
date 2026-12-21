# 5.0.0 RC2

The player now reports a damaged file when the decoder ends immediately without a duration or clock activity. This prevents accidental completion, replay loops and unwanted episode advancement. The Windows test covers failure, manual recovery and normal automatic advancement.

# 5.0.0 RC1

Aven Video Player opens videos maximized, reveals controls on movement anywhere by default and uses the Windows double-click interval. This revision updates populated history, queued writes, rate restoration, thumbnail reuse and subtitle renderer transitions. The existing installation and profile identities are retained.

# 4.0.0 preview

Aven adds timeline images, mini-player, a Home resume shortcut, integrated subtitle appearance controls, and shared keyboard and button seek timing. Fixes category visibility bindings, mixed subtitle drops, progress write races and conflicting reloads. Retains the original installation identity.

# 3.0.0 preview

RC2 rebuilds the native renderer when changing subtitle size and limits the initial window to the desktop work area. Windows builds use SDK 10.0.405.

Fullscreen gains a single edge row and separate seek feedback. Windowed controls leave the floating panel behind. Native position checks, queued seek replacement and thumb-aware mapping improve the timeline. Added subtitle size controls, keyboard interval settings and a native WPF regression test. Existing settings and database schema are retained.

# 2.0.0 preview

- Focused Home, secondary Library, matte controls and full-width timeline.
- Direct pointer capture, one seek per gesture and protection against delayed time events.
- Suppressed overlay wake during holds. Preserved prior speeds and settings.
- Deferred library queries, asynchronous startup waits, readable option labels and fullscreen chrome cleanup.
- Added installed and extracted Windows smoke tests. No schema changes.
