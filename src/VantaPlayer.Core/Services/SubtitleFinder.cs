namespace VantaPlayer.Core.Services;

/// <summary>Finds subtitle files that belong to a video (same base name, same folder or a Subs folder).</summary>
public static class SubtitleFinder
{
    private static readonly string[] SubFolders = { "Subs", "Subtitles", "subs", "subtitles", "Sub" };
    private static readonly string[] Priority = { ".srt", ".ass", ".ssa", ".vtt", ".idx", ".sub", ".smi" };

    public static List<string> Find(string videoPath)
    {
        var result = new List<string>();
        try
        {
            var dir = Path.GetDirectoryName(videoPath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return result;
            var baseName = Path.GetFileNameWithoutExtension(videoPath);

            var folders = new List<string> { dir };
            foreach (var sf in SubFolders)
            {
                var p = Path.Combine(dir, sf);
                if (Directory.Exists(p)) folders.Add(p);
            }

            foreach (var folder in folders)
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    if (!MediaFileTypes.IsSubtitle(file)) continue;
                    var name = Path.GetFileNameWithoutExtension(file);
                    bool matches = name.Equals(baseName, StringComparison.OrdinalIgnoreCase)
                                   || name.StartsWith(baseName + ".", StringComparison.OrdinalIgnoreCase)
                                   || name.StartsWith(baseName + "_", StringComparison.OrdinalIgnoreCase);
                    if (matches) result.Add(file);
                }
            }

            // VobSub: when both X.idx and X.sub exist, only the .idx should be loaded.
            var idxBases = result.Where(f => f.EndsWith(".idx", StringComparison.OrdinalIgnoreCase))
                                 .Select(f => Path.ChangeExtension(f, null))
                                 .ToHashSet(StringComparer.OrdinalIgnoreCase);
            result.RemoveAll(f => f.EndsWith(".sub", StringComparison.OrdinalIgnoreCase)
                                  && idxBases.Contains(Path.ChangeExtension(f, null)));

            result = result
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(f => Array.IndexOf(Priority, Path.GetExtension(f).ToLowerInvariant()))
                .ThenBy(f => f, NaturalStringComparer.Instance)
                .ToList();
        }
        catch
        {
            // Unreadable folder: simply no external subtitles.
        }
        return result;
    }
}
