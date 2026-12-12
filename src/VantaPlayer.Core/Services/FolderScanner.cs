namespace VantaPlayer.Core.Services;

/// <summary>Cancellable scan of a user-chosen folder for video files. Never touches anything else.</summary>
public static class FolderScanner
{
    public static List<string> Scan(string folder, bool recursive, CancellationToken ct, IProgress<int>? progress = null)
    {
        var found = new List<string>();
        var pending = new Stack<string>();
        pending.Push(folder);

        while (pending.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = pending.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    ct.ThrowIfCancellationRequested();
                    if (MediaFileTypes.IsVideo(file))
                    {
                        found.Add(file);
                        if (found.Count % 25 == 0) progress?.Report(found.Count);
                    }
                }
                if (recursive)
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        var name = Path.GetFileName(sub);
                        if (name.StartsWith('$') || name.StartsWith('.')) continue; // recycle bin, hidden dirs
                        pending.Push(sub);
                    }
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { }
        }

        progress?.Report(found.Count);
        return EpisodeParser.Sort(found);
    }

    /// <summary>Videos directly inside one folder (used to build the "next episode" queue for a single file).</summary>
    public static List<string> ListSiblings(string videoPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(videoPath);
            if (string.IsNullOrEmpty(dir)) return new List<string> { videoPath };
            var files = Directory.EnumerateFiles(dir).Where(MediaFileTypes.IsVideo).ToList();
            if (!files.Contains(videoPath, StringComparer.OrdinalIgnoreCase)) files.Add(videoPath);
            return EpisodeParser.Sort(files);
        }
        catch
        {
            return new List<string> { videoPath };
        }
    }
}
