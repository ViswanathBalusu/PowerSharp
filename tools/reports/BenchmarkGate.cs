using System.Globalization;
using System.Text;

namespace PowerSharp.Reports;

/// <summary>One value that a benchmark measured.</summary>
/// <param name="Name">The benchmark and the value, for example <c>Svg.SlideBytes</c>.</param>
/// <param name="Value">The number of bytes, or the ticks of a time.</param>
/// <param name="IsTime">Whether the value is a time. A time never fails the gate.</param>
internal sealed record BenchmarkValue(string Name, long Value, bool IsTime);

/// <summary>What became of a value since the previous night.</summary>
internal enum BenchmarkVerdict
{
    /// <summary>It grew by no more than the limit.</summary>
    Ok,

    /// <summary>The previous night did not measure it.</summary>
    New,

    /// <summary>A time grew by more than the limit; it is reported only.</summary>
    Warning,

    /// <summary>A size or an allocation grew by more than the limit, or is no longer measured.</summary>
    Regression,
}

/// <summary>One value of the night beside the one of the previous night.</summary>
/// <param name="Name">The name of the value.</param>
/// <param name="Previous">The value of the previous night, or <see langword="null"/>.</param>
/// <param name="Current">The value of this night, or <see langword="null"/> when it was not measured.</param>
/// <param name="Verdict">The result.</param>
internal sealed record BenchmarkComparison(string Name, BenchmarkValue? Previous, BenchmarkValue? Current, BenchmarkVerdict Verdict);

/// <summary>
/// The regression gate of the nightly benchmarks (T29.17.01, TR-SVG-013). Sizes and allocations are the same on every machine, so growth above the limit fails the
/// night; the machines of the nights differ in speed, so a time only gives a warning.
/// </summary>
internal static class BenchmarkGate
{
    /// <summary>The default for <c>--limit</c>, in percent.</summary>
    public const int DefaultLimit = 10;

    /// <summary>
    /// Reads the values of the named benchmarks from a results file. A line is a name and a record as .NET prints it, for example
    /// <c>Svg PageExportResult { Slide = 00:00:00.0180000, SlideBytes = 1234 }</c>. A value with a colon is a time; lines of other benchmarks are skipped.
    /// </summary>
    /// <param name="lines">The lines.</param>
    /// <param name="benchmarks">The names to read. When a name occurs more than once, its last line counts.</param>
    /// <returns>The values by name.</returns>
    /// <exception cref="FormatException">A line of a named benchmark cannot be read.</exception>
    public static SortedDictionary<string, BenchmarkValue> Parse(IEnumerable<string> lines, IReadOnlyCollection<string> benchmarks)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(benchmarks);
        SortedDictionary<string, BenchmarkValue> values = new(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            int space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0 || !benchmarks.Contains(line[..space], StringComparer.Ordinal))
            {
                continue;
            }

            int open = line.IndexOf('{', StringComparison.Ordinal);
            int close = line.LastIndexOf('}');
            if (open < 0 || close < open)
            {
                throw new FormatException($"the benchmark line '{line}' has no values in braces");
            }

            foreach (string part in line[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                string[] pair = part.Split('=', 2, StringSplitOptions.TrimEntries);
                string name = line[..space] + "." + pair[0];
                bool isTime = pair.Length == 2 && pair[1].Contains(':', StringComparison.Ordinal);
                long value = 0;
                if (isTime && TimeSpan.TryParseExact(pair[1], "c", CultureInfo.InvariantCulture, out TimeSpan time))
                {
                    value = time.Ticks;
                }
                else if (isTime || pair.Length != 2 || !long.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out value))
                {
                    throw new FormatException($"the benchmark line '{line}' has the value '{part}', which is neither a time nor a number of bytes");
                }

                values[name] = new BenchmarkValue(name, value, isTime);
            }
        }

        return values;
    }

    /// <summary>Compares a night with the previous one.</summary>
    /// <param name="previous">The values of the previous night.</param>
    /// <param name="current">The values of this night.</param>
    /// <param name="limit">The growth that is still accepted, in percent.</param>
    /// <returns>One comparison for each value of either night, ordered by name.</returns>
    public static IReadOnlyList<BenchmarkComparison> Compare(IReadOnlyDictionary<string, BenchmarkValue> previous, IReadOnlyDictionary<string, BenchmarkValue> current, int limit)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        List<BenchmarkComparison> comparisons = [];
        foreach (string name in previous.Keys.Union(current.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            BenchmarkValue? before = previous.GetValueOrDefault(name);
            BenchmarkValue? now = current.GetValueOrDefault(name);
            comparisons.Add(new BenchmarkComparison(name, before, now, Judge(before, now, limit)));
        }

        return comparisons;
    }

    /// <summary>Renders the comparison for the job summary.</summary>
    /// <param name="comparisons">The comparisons.</param>
    /// <param name="hasPrevious">Whether there was a previous night to compare with.</param>
    /// <param name="limit">The growth that is still accepted, in percent.</param>
    /// <returns>The Markdown.</returns>
    public static string RenderMarkdown(IReadOnlyList<BenchmarkComparison> comparisons, bool hasPrevious, int limit)
    {
        ArgumentNullException.ThrowIfNull(comparisons);
        StringBuilder md = new("## Benchmarks compared with the previous night\n\n");
        md.Append(hasPrevious
            ? $"Sizes and allocations that grow by more than {Number(limit)}% fail the night. Times are only reported, because the runners differ.\n\n"
            : "There are no results of a previous night, so nothing was compared.\n\n");
        md.Append("| Value | Previous | Now | Change | Result |\n|---|---:|---:|---:|---|\n");
        foreach (BenchmarkComparison comparison in comparisons)
        {
            md.Append("| ").Append(comparison.Name).Append(" | ").Append(Text(comparison.Previous)).Append(" | ").Append(Text(comparison.Current)).Append(" | ").Append(Change(comparison))
                .Append(" | ").Append(comparison.Verdict switch
                {
                    BenchmarkVerdict.Ok => "ok",
                    BenchmarkVerdict.New => "new",
                    BenchmarkVerdict.Warning => "warning: slower",
                    _ => comparison.Current is null ? "**missing**" : "**regression**",
                }).Append(" |\n");
        }

        return md.ToString();
    }

    private static BenchmarkVerdict Judge(BenchmarkValue? before, BenchmarkValue? now, int limit)
    {
        if (before is null)
        {
            return BenchmarkVerdict.New;
        }

        // A value that disappears would otherwise switch its gate off unnoticed.
        if (now is null)
        {
            return before.IsTime ? BenchmarkVerdict.Warning : BenchmarkVerdict.Regression;
        }

        if ((Int128)now.Value * 100 <= (Int128)before.Value * (100 + limit))
        {
            return BenchmarkVerdict.Ok;
        }

        return now.IsTime ? BenchmarkVerdict.Warning : BenchmarkVerdict.Regression;
    }

    private static string Text(BenchmarkValue? value)
    {
        return value switch
        {
            null => "-",
            { IsTime: true } => TimeSpan.FromTicks(value.Value).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms",
            _ => Number(value.Value) + " B",
        };
    }

    private static string Change(BenchmarkComparison comparison)
    {
        return comparison is { Previous.Value: > 0, Current: not null }
            ? ((comparison.Current.Value - comparison.Previous.Value) * 100.0 / comparison.Previous.Value).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "%"
            : "-";
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
