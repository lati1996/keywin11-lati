using System.Windows;

namespace KeyWin11Lati.Core.Prediction;

/// <summary>
/// Unified bilingual (English + Vietnamese) prefix completion, Telex-aware diacritic suggestion,
/// next-word prediction, and swipe gesture decoding engine.
/// </summary>
public sealed class WordSuggestionEngine
{
    private readonly IReadOnlyList<LexiconEntry> _entries;
    private readonly IReadOnlyDictionary<char, LexiconEntry[]> _entriesByFirstChar;
    private readonly IReadOnlyDictionary<string, string[]> _bigrams;

    public SwipePathDecoder SwipeDecoder { get; }

    public WordSuggestionEngine()
    {
        _entries = BilingualLexicon.Entries;
        _entriesByFirstChar = BilingualLexicon.EntriesByFirstAsciiChar;
        _bigrams = BilingualLexicon.NextWordBigrams;
        SwipeDecoder = new SwipePathDecoder(_entries);
    }

    public IReadOnlyList<string> GetPrefixSuggestions(
        string rawTyped,
        string? previousWord,
        SuggestionLanguageMode languageMode,
        int maxResults = 6)
    {
        string folded = BilingualLexicon.FoldToAsciiLower(rawTyped);
        if (string.IsNullOrEmpty(folded))
        {
            return GetNextWordPredictions(previousWord, languageMode, maxResults);
        }

        string telexNormalized = BilingualLexicon.NormalizeTelexToAscii(folded);
        bool? preferVietnamese = ResolveContextLanguage(previousWord, languageMode);

        var scored = new List<(string Word, double Score)>(64);

        // Indexed O(1) bucket lookup by first ASCII letter (~25x faster than scanning entire lexicon).
        IEnumerable<LexiconEntry> bucket = _entriesByFirstChar.TryGetValue(folded[0], out var primaryBucket)
            ? primaryBucket
            : _entries;

        foreach (var entry in bucket)
        {
            if (languageMode == SuggestionLanguageMode.Vietnamese && entry.Language != WordLanguage.Vietnamese)
            {
                continue;
            }

            if (languageMode == SuggestionLanguageMode.English && entry.Language != WordLanguage.English)
            {
                continue;
            }

            double matchScore = ComputePrefixScore(entry.AsciiKey, folded, telexNormalized, entry.Language);
            if (matchScore <= 0)
            {
                continue;
            }

            double total = matchScore + (entry.Weight * 0.45);

            if (preferVietnamese is true && entry.Language == WordLanguage.Vietnamese)
            {
                total += 14.0;
            }
            else if (preferVietnamese is false && entry.Language == WordLanguage.English)
            {
                total += 14.0;
            }

            // Slightly reward accented Vietnamese words when typing their exact ASCII skeleton
            // so e.g. "khong" -> "không", "duoc" -> "được", "tieng" -> "tiếng", "viet" -> "việt"/"viết".
            if (entry.Language == WordLanguage.Vietnamese &&
                (entry.AsciiKey == folded || entry.AsciiKey == telexNormalized))
            {
                total += 16.0;
            }

            scored.Add((entry.Word, total));
        }

        scored.Sort((a, b) => b.Score.CompareTo(a.Score));

        var results = new List<string>(maxResults);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (word, _) in scored)
        {
            if (seen.Add(word))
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

    public IReadOnlyList<string> GetNextWordPredictions(
        string? previousWord,
        SuggestionLanguageMode languageMode,
        int maxResults = 6)
    {
        var results = new List<string>(maxResults);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(previousWord))
        {
            string trimmed = previousWord.Trim();
            if (_bigrams.TryGetValue(trimmed, out var direct))
            {
                AddFiltered(direct, languageMode, results, seen, maxResults);
            }

            string folded = BilingualLexicon.FoldToAsciiLower(trimmed);
            if (results.Count < maxResults && _bigrams.TryGetValue(folded, out var foldedMatches))
            {
                AddFiltered(foldedMatches, languageMode, results, seen, maxResults);
            }
        }

        if (results.Count < maxResults)
        {
            var starters = languageMode switch
            {
                SuggestionLanguageMode.Vietnamese => BilingualLexicon.DefaultStartersVietnamese,
                SuggestionLanguageMode.English => BilingualLexicon.DefaultStartersEnglish,
                _ => BilingualLexicon.DefaultStartersBilingual
            };

            AddFiltered(starters, languageMode, results, seen, maxResults);
        }

        return results;
    }

    public IReadOnlyList<string> DecodeSwipe(
        IReadOnlyList<Point> normalizedPath,
        IReadOnlyList<char> visitedKeys,
        string? previousWord,
        SuggestionLanguageMode languageMode,
        int maxResults = 6)
    {
        return SwipeDecoder.Decode(normalizedPath, visitedKeys, previousWord, languageMode, maxResults);
    }

    public static string ApplyCasing(string word, bool capitalizeFirst, bool allCaps)
    {
        if (string.IsNullOrEmpty(word))
        {
            return word;
        }

        if (allCaps)
        {
            return word.ToUpperInvariant();
        }

        if (capitalizeFirst)
        {
            return char.ToUpperInvariant(word[0]) + word[1..];
        }

        return word;
    }

    private static double ComputePrefixScore(
        string candidateAscii,
        string folded,
        string telexNormalized,
        WordLanguage language)
    {
        if (candidateAscii.Equals(folded, StringComparison.Ordinal))
        {
            return 220.0;
        }

        if (language == WordLanguage.Vietnamese &&
            telexNormalized.Length >= 2 &&
            candidateAscii.Equals(telexNormalized, StringComparison.Ordinal))
        {
            return 215.0;
        }

        if (candidateAscii.StartsWith(folded, StringComparison.Ordinal))
        {
            int extra = candidateAscii.Length - folded.Length;
            return Math.Max(90.0, 175.0 - extra * 10.0);
        }

        if (language == WordLanguage.Vietnamese &&
            telexNormalized.Length >= 2 &&
            candidateAscii.StartsWith(telexNormalized, StringComparison.Ordinal))
        {
            int extra = candidateAscii.Length - telexNormalized.Length;
            return Math.Max(85.0, 168.0 - extra * 10.0);
        }

        // Mild 1-edit typo forgiveness for prefixes of length >= 4.
        if (folded.Length >= 4 &&
            Math.Abs(candidateAscii.Length - folded.Length) <= 1 &&
            candidateAscii[0] == folded[0] &&
            ComputeEditDistanceAtMostOne(candidateAscii, folded))
        {
            return 72.0;
        }

        return 0.0;
    }

    private static bool ComputeEditDistanceAtMostOne(string a, string b)
    {
        int lenA = a.Length;
        int lenB = b.Length;
        if (Math.Abs(lenA - lenB) > 1)
        {
            return false;
        }

        int i = 0, j = 0, diffs = 0;
        while (i < lenA && j < lenB)
        {
            if (a[i] == b[j])
            {
                i++;
                j++;
            }
            else
            {
                if (++diffs > 1)
                {
                    return false;
                }

                if (lenA > lenB) i++;
                else if (lenB > lenA) j++;
                else { i++; j++; }
            }
        }

        if (i < lenA || j < lenB)
        {
            diffs++;
        }

        return diffs <= 1;
    }

    private static bool? ResolveContextLanguage(string? previousWord, SuggestionLanguageMode mode)
    {
        if (mode == SuggestionLanguageMode.Vietnamese) return true;
        if (mode == SuggestionLanguageMode.English) return false;
        if (string.IsNullOrWhiteSpace(previousWord)) return null;
        return BilingualLexicon.IsLikelyVietnamese(previousWord.Trim());
    }

    private static void AddFiltered(
        IEnumerable<string> words,
        SuggestionLanguageMode mode,
        List<string> results,
        HashSet<string> seen,
        int maxResults)
    {
        foreach (var word in words)
        {
            if (results.Count >= maxResults)
            {
                break;
            }

            if (mode == SuggestionLanguageMode.English && word.Any(c => c > 127))
            {
                continue;
            }

            if (seen.Add(word))
            {
                results.Add(word);
            }
        }
    }
}
