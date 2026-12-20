# Verifying Aven 4

The production installer and portable package are built before any test-only code is compiled. The Windows workflow verifies the previous installer digest, installs VANTA 3 RC2 and upgrades in the same directory. It checks packaged dependency hashes, opens the installed and portable builds and uninstalls the test installation.

The separate smoke build runs on a disposable Windows desktop. It uses native mouse input for category switches, a timeline click and drag, and a timed press on the picture. It sends WPF keyboard events to the video overlay. A generated Orbit clip and its subtitle file exercise the real playback engine. The build log archive contains playback.txt and screenshots of unobstructed application windows.

## Additional checks for a physical PC

- Try a touchpad hold, release outside the window and switch focus during the hold. Confirm normal speed returns.
- Test Windows 10 and Windows 11, changing the scale between 100% and 200% and moving between monitors.
- Test long movies at 1080p and 4K. Record dropped frames, audio drift and CPU, GPU and memory use. Include the graphics driver and codec.
- Compare SRT, ASS, SSA and bitmap subtitles. Change tracks, delay and appearance while playing and paused.
- Test changing media while a preview is decoding or a subtitle refresh is pending. Verify the new movie keeps its own settings.
- Verify Start menu shortcuts, user-selected file associations, non-default installation paths and an upgrade with an existing populated library.

See [current observations](../DEVELOPMENT_STATUS.md) and [older checklists](history/3.0-test-checklists.md).
