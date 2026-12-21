# Verifying Aven Video Player 5

The production installer and portable package are built before any test-only code is compiled. The Windows workflow verifies the previous installer digest, installs Aven 4 RC1 and upgrades in the same directory. It checks packaged dependency hashes, opens the installed and portable builds and uninstalls the test installation.

The installed file command test checks that the registry points to the right binary and passes a video path containing spaces. It polls the installed application’s window for maximization. This exercises the same command as Open With without changing the selected default application.

The separate smoke build runs on a disposable Windows desktop. It uses native mouse input for category switches, a timeline click and drag, pointer reveal, single and double clicks and a timed press on the picture. It sends WPF keyboard events to the video overlay. A generated Orbit clip and its subtitle file exercise the real playback engine. The build log archive contains playback.txt and screenshots of unobstructed application windows.

## Comparing playback builds

Use an isolated disposable Windows account and separate source trees for 6f37b15 and the V5 candidate. Copy [the measurement harness](validation/Comparison.cs.txt) to src/VantaPlayer.App/Comparison.cs in each throwaway tree. Add `Benchmark(window);` immediately after `window.Show();` in App.xaml.cs. Never distribute these test builds. Redirect AppPaths.DataDir to a temporary test directory for each profile.

Generate 22 seconds of H.264 test video for each size with FFmpeg. Run from the same desktop, power profile and window size. Put the two files one directory above the process working directory. Build Release and run the executable from that working directory. The harness appends measure.txt and exits. Repeat after warm-up. Check that the state is Playing and the clock advanced for every sample.

```powershell
foreach ($size in '1920x1080','3840x2160') {
  ffmpeg -f lavfi -i "testsrc2=size=$($size):rate=24" -t 22 -c:v libx264 -preset ultrafast -pix_fmt yuv420p "../bench-$size.mp4"
}
```

For screenshots and first visible output, use the Windows workflow instead. The comparison harness records the native clock only.

## Additional checks for a physical PC

- Try a touchpad hold, release outside the window and switch focus during the hold. Confirm normal speed returns.
- Test Windows 10 and Windows 11, changing the scale between 100% and 200% and moving between monitors.
- Test long movies at 1080p and 4K. Record dropped frames, audio drift and CPU, GPU and memory use. Include the graphics driver and codec.
- Compare SRT, ASS, SSA and bitmap subtitles. Change tracks, delay and appearance while playing and paused.
- Test changing media while a preview is decoding or a subtitle refresh is pending. Verify the new movie keeps its own settings.
- Verify Start menu shortcuts, user-selected file associations, non-default installation paths and an upgrade with an existing populated library.

See [current observations](../DEVELOPMENT_STATUS.md) and [older checklists](history/3.0-test-checklists.md).
