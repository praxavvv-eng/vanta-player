using System.Text.RegularExpressions;

namespace VantaPlayer.Core.Services;

/// <summary>Detects common episode numbering patterns in file names and orders episodes naturally.</summary>
public static class EpisodeParser
{
    private static readonly Regex[] Patterns =
    {
        new(@"(?i)S(?:eason)?[ ._-]*([0-9]{1,2})[ ._-]*E(?:pisode|p)?[ ._-]*([0-9]{1,4})", RegexOptions.Compiled),                  // S01E02
        new(@"(?<![a-z0-9])([0-9]{1,2})x([0-9]{1,3})(?![0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase),  // 1x02
        new(@"(?:^|[^A-Za-z0-9])(?:EP|E|Episode)[ ._-]*([0-9]{1,4})(?![0-9])", RegexOptions.Compiled | RegexOptions.IgnoreCase), // E02, EP02
        new(@"[ _.\]\)]-[ _.]*([0-9]{1,4})(?:v[0-9])?(?:[ _.\[\(]|$)", RegexOptions.Compiled),   // "Show - 05 [1080p]"
    };

    public static bool TryParse(string fileNameOrPath, out int season, out int episode)
    {
        season = 0;
        episode = 0;
        var name = Path.GetFileNameWithoutExtension(fileNameOrPath);

        var m = Patterns[0].Match(name);
        if (m.Success)
        {
            season = int.Parse(m.Groups[1].Value);
            episode = int.Parse(m.Groups[2].Value);
            return true;
        }
        m = Patterns[1].Match(name);
        if (m.Success)
        {
            season = int.Parse(m.Groups[1].Value);
            episode = int.Parse(m.Groups[2].Value);
            return true;
        }
        for (int i = 2; i < Patterns.Length; i++)
        {
            m = Patterns[i].Match(name);
            if (m.Success)
            {
                episode = int.Parse(m.Groups[1].Value);
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Sorts by folder, then by (season, episode) for files that look like episodes, then by natural name.
    /// Files that look like episodes come before files that do not, which keeps the order transitive.
    /// </summary>
    public static List<string> Sort(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        list.Sort(Compare);
        return list;
    }

    public static int Compare(string? a, string? b)
    {
        if (ReferenceEquals(a, b)) return 0;
        if (a is null) return -1;
        if (b is null) return 1;

        int dir = NaturalStringComparer.Instance.Compare(Path.GetDirectoryName(a), Path.GetDirectoryName(b));
        if (dir != 0) return dir;

        bool pa = TryParse(a, out int sa, out int ea);
        bool pb = TryParse(b, out int sb, out int eb);
        if (pa != pb) return pa ? -1 : 1;
        if (pa)
        {
            int c = sa.CompareTo(sb);
            if (c != 0) return c;
            c = ea.CompareTo(eb);
            if (c != 0) return c;
        }
        return NaturalStringComparer.Instance.Compare(Path.GetFileName(a), Path.GetFileName(b));
    }
}
