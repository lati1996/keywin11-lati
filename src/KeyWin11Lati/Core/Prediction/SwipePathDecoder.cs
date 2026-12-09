using System.Windows;

namespace KeyWin11Lati.Core.Prediction;

/// <summary>
/// SHARK2-inspired geometric gesture decoder for glide/swipe typing across QWERTY letter keys.
/// Decodes both English and Vietnamese words accurately at any keyboard aspect ratio.
/// </summary>
public sealed class SwipePathDecoder
{
    private const int ResampleCount = 24;

    private static readonly IReadOnlyDictionary<char, Point> CanonicalQwertyCenters = BuildCanonicalCenters();

    private readonly IReadOnlyList<LexiconEntry> _entries;
    private readonly Dictionary<string, Point[]> _templateCache = new(StringComparer.Ordinal);
    private readonly Dictionary<char, Point> _keyCenters;

    public SwipePathDecoder(
        IReadOnlyList<LexiconEntry>? entries = null,
        IReadOnlyDictionary<char, Point>? customKeyCenters = null)
    {
        _entries = entries ?? BilingualLexicon.Entries;
        _keyCenters = new Dictionary<char, Point>(CanonicalQwertyCenters);
        if (customKeyCenters is not null)
        {
            UpdateKeyCenters(customKeyCenters);
        }
    }

    public void UpdateKeyCenters(IReadOnlyDictionary<char, Point> normalizedCenters)
    {
        bool changed = false;
        foreach (var (ch, pt) in normalizedCenters)
        {
            char lower = char.ToLowerInvariant(ch);
            if (!_keyCenters.TryGetValue(lower, out var existing) ||
                Math.Abs(existing.X - pt.X) > 0.005 ||
                Math.Abs(existing.Y - pt.Y) > 0.005)
            {
                _keyCenters[lower] = pt;
                changed = true;
            }
        }

        if (changed)
        {
            _templateCache.Clear();
        }
    }

    public IReadOnlyList<string> Decode(
        IReadOnlyList<Point> normalizedPath,
        IReadOnlyList<char> visitedKeys,
        string? previousWord,
        SuggestionLanguageMode languageMode,
        int maxResults = 6)
    {
        if (normalizedPath.Count < 2)
        {
            return [];
        }

        var userSamples = Resample(normalizedPath, ResampleCount);
        var startPt = userSamples[0];
        var endPt = userSamples[^1];
        double pathLength = ComputePolylineLength(normalizedPath);

        string visitedSequence = CollapseConsecutive(visitedKeys);
        bool? preferVietnamese = ResolveContextLanguage(previousWord, languageMode);

        // Typical key width in normalized [0..1] letter-block space is ~0.10.
        const double maxEndpointDist = 0.23;

        var scored = new List<(string Word, double Score)>(64);

        foreach (var entry in _entries)
        {
            if (languageMode == SuggestionLanguageMode.Vietnamese && entry.Language != WordLanguage.Vietnamese)
            {
                continue;
            }

            if (languageMode == SuggestionLanguageMode.English && entry.Language != WordLanguage.English)
            {
                continue;
            }

            string ascii = entry.AsciiKey;
            if (ascii.Length < 2)
            {
                continue;
            }

            if (!_keyCenters.TryGetValue(ascii[0], out var firstKeyPt) ||
                !_keyCenters.TryGetValue(ascii[^1], out var lastKeyPt))
            {
                continue;
            }

            double dStart = Distance(startPt, firstKeyPt);
            if (dStart > maxEndpointDist)
            {
                continue;
            }

            double dEnd = Distance(endPt, lastKeyPt);
            if (dEnd > maxEndpointDist)
            {
                continue;
            }

            var template = GetOrBuildTemplate(ascii);
            if (template is null)
            {
                continue;
            }

            double shapeDist = ComputeMeanPointDistance(userSamples, template);

            // Also reward words whose letters appear in order within the visited key stream.
            double subseqRatio = ComputeSubsequenceCoverage(ascii, visitedSequence);

            // Penalize huge length mismatch when swiping short paths.
            double idealLength = ComputeWordIdealLength(ascii);
            double lengthPenalty = Math.Abs(pathLength - idealLength) * 0.22;

            // Lower score = better match.
            double score = (shapeDist * 1.35)
                         + (dStart * 1.10)
                         + (dEnd * 1.15)
                         + lengthPenalty
                         - (subseqRatio * 0.085)
                         - (entry.Weight / 1000.0 * 0.28);

            if (preferVietnamese is true && entry.Language == WordLanguage.Vietnamese)
            {
                score -= 0.032;
            }
            else if (preferVietnamese is false && entry.Language == WordLanguage.English)
            {
                score -= 0.032;
            }

            if (score < 0.42)
            {
                scored.Add((entry.Word, score));
            }
        }

        scored.Sort((a, b) => a.Score.CompareTo(b.Score));

        var results = new List<string>(maxResults);
        var seenWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, _) in scored)
        {
            if (seenWords.Add(word))
            {
                results.Add(word);
                if (results.Count >= maxResults)
                {
                    break;
                }
            }
        }

        return results;
    }

    public static Point[] BuildIdealPathForWord(string asciiWord, IReadOnlyDictionary<char, Point>? centers = null)
    {
        var map = centers ?? CanonicalQwertyCenters;
        var raw = new List<Point>(asciiWord.Length);
        char prev = '\0';
        foreach (char ch in asciiWord)
        {
            char lower = char.ToLowerInvariant(ch);
            if (lower == prev)
            {
                continue;
            }

            if (map.TryGetValue(lower, out var pt))
            {
                raw.Add(pt);
                prev = lower;
            }
        }

        if (raw.Count == 0)
        {
            return [];
        }

        if (raw.Count == 1)
        {
            raw.Add(raw[0]);
        }

        return raw.ToArray();
    }

    private Point[]? GetOrBuildTemplate(string asciiWord)
    {
        if (_templateCache.TryGetValue(asciiWord, out var cached))
        {
            return cached;
        }

        var raw = BuildIdealPathForWord(asciiWord, _keyCenters);
        if (raw.Length < 2)
        {
            return null;
        }

        var resampled = Resample(raw, ResampleCount);
        _templateCache[asciiWord] = resampled;
        return resampled;
    }

    private double ComputeWordIdealLength(string asciiWord)
    {
        var raw = BuildIdealPathForWord(asciiWord, _keyCenters);
        return ComputePolylineLength(raw);
    }

    private static bool? ResolveContextLanguage(string? previousWord, SuggestionLanguageMode mode)
    {
        if (mode == SuggestionLanguageMode.Vietnamese) return true;
        if (mode == SuggestionLanguageMode.English) return false;
        if (string.IsNullOrWhiteSpace(previousWord)) return null;
        return BilingualLexicon.IsLikelyVietnamese(previousWord.Trim());
    }

    private static Point[] Resample(IReadOnlyList<Point> points, int count)
    {
        var output = new Point[count];
        if (points.Count == 0)
        {
            return output;
        }

        double totalLen = ComputePolylineLength(points);
        if (totalLen < 1e-6)
        {
            for (int i = 0; i < count; i++)
            {
                output[i] = points[0];
            }

            return output;
        }

        double step = totalLen / (count - 1);
        output[0] = points[0];
        int outIdx = 1;
        double accumulated = 0.0;

        for (int i = 1; i < points.Count && outIdx < count; i++)
        {
            var prev = points[i - 1];
            var curr = points[i];
            double segLen = Distance(prev, curr);
            if (segLen < 1e-6)
            {
                continue;
            }

            while (accumulated + segLen >= step && outIdx < count)
            {
                double remain = step - accumulated;
                double t = remain / segLen;
                var interp = new Point(
                    prev.X + (curr.X - prev.X) * t,
                    prev.Y + (curr.Y - prev.Y) * t);
                output[outIdx++] = interp;
                prev = interp;
                segLen = Distance(prev, curr);
                accumulated = 0.0;
            }

            accumulated += segLen;
        }

        while (outIdx < count)
        {
            output[outIdx++] = points[^1];
        }

        return output;
    }

    private static double ComputePolylineLength(IReadOnlyList<Point> points)
    {
        double sum = 0.0;
        for (int i = 1; i < points.Count; i++)
        {
            sum += Distance(points[i - 1], points[i]);
        }

        return sum;
    }

    private static double ComputeMeanPointDistance(Point[] a, Point[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        if (n == 0)
        {
            return 1.0;
        }

        double sum = 0.0;
        for (int i = 0; i < n; i++)
        {
            sum += Distance(a[i], b[i]);
        }

        return sum / n;
    }

    private static double Distance(Point a, Point b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static string CollapseConsecutive(IReadOnlyList<char> chars)
    {
        if (chars.Count == 0)
        {
            return string.Empty;
        }

        var buf = new char[chars.Count];
        int len = 0;
        char prev = '\0';
        foreach (char c in chars)
        {
            char lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' && lower != prev)
            {
                buf[len++] = lower;
                prev = lower;
            }
        }

        return new string(buf, 0, len);
    }

    private static double ComputeSubsequenceCoverage(string word, string visited)
    {
        if (word.Length == 0 || visited.Length == 0)
        {
            return 0.0;
        }

        int wi = 0;
        for (int vi = 0; vi < visited.Length && wi < word.Length; vi++)
        {
            if (visited[vi] == word[wi])
            {
                wi++;
            }
        }

        return (double)wi / word.Length;
    }

    private static IReadOnlyDictionary<char, Point> BuildCanonicalCenters()
    {
        // Standard US ANSI QWERTY stagger normalized into [0..1] x [0..1].
        var map = new Dictionary<char, Point>(26);

        string row1 = "qwertyuiop";
        for (int i = 0; i < row1.Length; i++)
        {
            map[row1[i]] = new Point((i + 0.5) / 10.0, 0.16);
        }

        string row2 = "asdfghjkl";
        for (int i = 0; i < row2.Length; i++)
        {
            map[row2[i]] = new Point((i + 0.75) / 10.0, 0.50);
        }

        string row3 = "zxcvbnm";
        for (int i = 0; i < row3.Length; i++)
        {
            map[row3[i]] = new Point((i + 1.25) / 10.0, 0.84);
        }

        return map;
    }
}
