using AIDataAnalyst.Application.Models.Statistics;

namespace AIDataAnalyst.Application.DataProcessing.Statistics;

/// <summary>Builds the frequency profile of a categorical column.</summary>
public static class FrequencyAnalyzer
{
    /// <summary>
    /// Counts distinct values and returns the most frequent ones.
    /// </summary>
    /// <param name="values">Non-missing values, already trimmed.</param>
    /// <param name="topCount">How many of the most frequent values to keep.</param>
    public static CategoricalStatistics Analyse(IReadOnlyList<string> values, int topCount = 15)
    {
        if (values.Count == 0)
        {
            return new CategoricalStatistics();
        }

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var value in values)
        {
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        var ordered = counts
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.Ordinal)
            .ToArray();

        var top = ordered
            .Take(topCount)
            .Select(kvp => new CategoryFrequency
            {
                Value = kvp.Key,
                Count = kvp.Value,
                Percentage = Math.Round(kvp.Value * 100d / values.Count, 2)
            })
            .ToArray();

        return new CategoricalStatistics
        {
            UniqueCount = counts.Count,
            TopValues = top,
            Mode = ordered[0].Key,
            ModeCount = ordered[0].Value,
            NormalisedEntropy = NormalisedEntropy(counts.Values, values.Count)
        };
    }

    /// <summary>
    /// Shannon entropy divided by its maximum for the observed number of categories, giving a 0..1
    /// score. Near zero means one value dominates; near one means values are evenly spread. Used to
    /// flag columns that are constant or near-constant and therefore carry no information.
    /// </summary>
    public static double NormalisedEntropy(IEnumerable<int> counts, int total)
    {
        if (total <= 0)
        {
            return 0d;
        }

        var materialised = counts as IReadOnlyCollection<int> ?? counts.ToArray();

        if (materialised.Count <= 1)
        {
            return 0d;
        }

        var entropy = 0d;

        foreach (var count in materialised)
        {
            if (count <= 0)
            {
                continue;
            }

            var probability = count / (double)total;
            entropy -= probability * Math.Log2(probability);
        }

        var maxEntropy = Math.Log2(materialised.Count);

        return maxEntropy < double.Epsilon ? 0d : Math.Round(entropy / maxEntropy, 4);
    }

    /// <summary>
    /// Finds values that are almost certainly the same category written differently — differing
    /// only by case, surrounding whitespace or internal spacing.
    /// </summary>
    /// <returns>Groups of variants, largest group first. Groups of one are not returned.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> FindInconsistentVariants(
        IEnumerable<string> distinctValues,
        int maxGroups = 5)
    {
        var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var value in distinctValues)
        {
            var key = Canonicalise(value);

            if (!groups.TryGetValue(key, out var bucket))
            {
                bucket = new List<string>();
                groups[key] = bucket;
            }

            if (!bucket.Contains(value, StringComparer.Ordinal))
            {
                bucket.Add(value);
            }
        }

        return groups.Values
            .Where(g => g.Count > 1)
            .OrderByDescending(g => g.Count)
            .Take(maxGroups)
            .Select(g => (IReadOnlyList<string>)g)
            .ToArray();
    }

    private static string Canonicalise(string value)
    {
        Span<char> buffer = value.Length <= 256 ? stackalloc char[value.Length] : new char[value.Length];
        var length = 0;

        foreach (var c in value)
        {
            if (char.IsWhiteSpace(c) || c == '_' || c == '-')
            {
                continue;
            }

            buffer[length++] = char.ToLowerInvariant(c);
        }

        return new string(buffer[..length]);
    }
}
