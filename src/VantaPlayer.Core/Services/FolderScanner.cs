using VantaPlayer.Core.Models;

namespace VantaPlayer.Core.Services;

/// <summary>Cancellable scan of a user-chosen folder for media files. Never touches anything else.</summary>
public static class FolderScanner
{
    /// <summary>
    /// Scans <paramref name="folder"/>. Sub-folders that are links (junctions, symbolic links, other reparse points)
    /// are skipped so a link can never lead the scan to a location the user did not choose or into a loop.
    /// The folder the user picked itself is always scanned, even if it is a link.
    /// </summary>
    public static List<string> Scan(string folder, bool recursive, CancellationToken ct, IProgress<int>? progress = null,
                                    MediaScope scope = MediaScope.All)
    {
        var found = new List<string>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(folder);

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            try
            {
                if (!visitedDirs.Add(NormalizeDir(dir))) continue;   // already scanned through another path

                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!MediaFileTypes.Matches(file, scope)) continue;
                    if (!seenFiles.Add(file)) continue;
                    found.Add(file);
                    if (found.Count % 25 == 0) progress?.Report(found.Count);
                }

                if (!recursive) continue;
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    ct.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(sub);
                    if (name.StartsWith('$') || name.StartsWith('.')) continue;   // recycle bin, hidden folders
                    if (IsLink(sub)) continue;
                    pending.Push(sub);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { }
        }

        progress?.Report(found.Count);
        return EpisodeParser.Sort(found);
    }

    /// <summary>Media of the same kind directly inside the file's folder (the "next episode / next track" queue).</summary>
    public static List<string> ListSiblings(string mediaPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(mediaPath);
            if (string.IsNullOrEmpty(dir)) return new List<string> { mediaPath };
            var kind = MediaFileTypes.KindOf(mediaPath);
            var files = Directory.EnumerateFiles(dir)
                .Where(f => MediaFileTypes.IsPlayableMedia(f) && MediaFileTypes.KindOf(f) == kind)
                .ToList();
            if (!files.Contains(mediaPath, StringComparer.OrdinalIgnoreCase)) files.Add(mediaPath);
            return EpisodeParser.Sort(files);
        }
        catch
        {
            return new List<string> { mediaPath };
        }
    }

    public static bool IsLink(string directory)
    {
        try { return (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0; }
        catch { return true; /* cannot inspect it: do not follow it */ }
    }

    private static string NormalizeDir(string dir)
        => Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
