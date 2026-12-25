// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Tests.Shaping.Expectations;

/// <summary>One glyph of an expectation, in the convention of the files: the offset leads from the pen to the horizontal origin of the glyph, also in vertical text.</summary>
/// <param name="GlyphId">The glyph.</param>
/// <param name="Cluster">The UTF-16 index of its cluster in the item.</param>
/// <param name="Position">Its advance and offset in font units.</param>
internal readonly record struct ExpectedGlyph(int GlyphId, int Cluster, GlyphPosition Position)
{
    /// <summary>Writes the glyph as the files do: <c>glyph=cluster@dx,dy+ax,ay</c>, without the parts that are zero.</summary>
    public override string ToString()
    {
        string offset = Position.XOffset == 0 && Position.YOffset == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"@{Position.XOffset},{Position.YOffset}");
        string height = Position.YAdvance == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $",{Position.YAdvance}");
        return string.Create(CultureInfo.InvariantCulture, $"{GlyphId}={Cluster}{offset}+{Position.XAdvance}{height}");
    }
}

/// <summary>A row of an expectation file; README.md beside the files describes the fields.</summary>
internal sealed record ShapingExpectation(int Line, string Font, string Script, string Language, string Direction, string Settings, string Before, string Text, string After, string Expected, string Note);

/// <summary>What a file of expectations gave.</summary>
/// <param name="FileName">The name of the file.</param>
/// <param name="Cases">The number of its cases.</param>
/// <param name="Known">The number of cases that differ and are listed in <c>known-differences.txt</c> with the reason.</param>
/// <param name="Differences">The other cases that the shaper does not meet, each with the glyphs that differ, and the listed ones that it meets.</param>
internal sealed record ShapingExpectationReport(string FileName, int Cases, int Known, IReadOnlyList<string> Differences)
{
    private const int MaxShown = 25;

    public override string ToString()
    {
        var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{FileName}: {Cases - Known - Differences.Count} of {Cases} shaping expectations hold, {Known} differ as listed"));
        foreach (string difference in Differences.Take(MaxShown))
        {
            text.Append('\n').Append(difference);
        }

        return (Differences.Count > MaxShown ? text.Append(CultureInfo.InvariantCulture, $"\n... and {Differences.Count - MaxShown} more") : text).ToString();
    }
}

/// <summary>
/// Reads the shaping expectations (T12.22.03, TR-LYT-004) and compares the glyphs of <see cref="TextShaper"/> with them. The expectations come from an implementation
/// that is independent of PowerSharp (README.md beside the files says how), the fonts from the font corpus.
/// </summary>
internal static class ShapingExpectationRunner
{
    private const int FieldCount = 8;
    private const string KnownDifferencesFile = "known-differences.txt";

    private static readonly ConcurrentDictionary<string, Lazy<FontFace>> s_faces = new(StringComparer.Ordinal);

    /// <summary>Gets the directory of the files.</summary>
    internal static string Directory => Path.Combine(TestFontFiles.Default.RepositoryRoot, "tests", "PowerSharp.Text.Tests", "Shaping", "Expectations");

    /// <summary>Runs a file.</summary>
    internal static ShapingExpectationReport Run(string fileName)
    {
        return Run(fileName, File.ReadLines(Path.Combine(Directory, fileName), Encoding.UTF8));
    }

    /// <summary>Runs lines as if they were those of a file.</summary>
    internal static ShapingExpectationReport Run(string fileName, IEnumerable<string> lines)
    {
        return Run(fileName, lines, File.ReadLines(Path.Combine(Directory, KnownDifferencesFile), Encoding.UTF8));
    }

    /// <summary>Runs lines as if they were those of a file, with the lines of a list of known differences.</summary>
    internal static ShapingExpectationReport Run(string fileName, IEnumerable<string> lines, IEnumerable<string> knownDifferences)
    {
        ShapingExpectation[] cases = [.. Parse(fileName, lines)];
        HashSet<string> known = [.. ParseKnownDifferences(knownDifferences).Where(entry => entry.FileName == fileName).Select(static entry => entry.Key)];
        List<string> differences = [];
        int differing = 0;
        foreach (ShapingExpectation expectation in cases)
        {
            string? difference = Compare(expectation);
            if (!known.Remove(KeyOf(expectation)))
            {
                differences.AddRange(difference is null ? [] : [difference]);
            }
            else if (difference is null)
            {
                differences.Add($"{KeyOf(expectation)} is listed in {KnownDifferencesFile} and holds: remove the entry");
            }
            else
            {
                differing++;
            }
        }

        differences.AddRange(known.Order(StringComparer.Ordinal).Select(static key => $"{key} is listed in {KnownDifferencesFile} and is no case of the file"));
        return new ShapingExpectationReport(fileName, cases.Length, differing, differences);
    }

    /// <summary>Reads the list of known differences: a line <c>## reason</c> starts a group, and each other line names a file and a case (<see cref="KeyOf"/>).</summary>
    /// <exception cref="FormatException">An entry comes before the first reason or does not have the fields.</exception>
    internal static IEnumerable<(string FileName, string Key, string Reason)> ParseKnownDifferences(IEnumerable<string> lines)
    {
        string? reason = null;
        foreach (string line in lines)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                reason = line[3..];
            }
            else if (line.Length > 0 && line[0] != '#')
            {
                string[] fields = line.Split('\t', 2);
                yield return reason is not null && fields.Length == 2 ? (fields[0], fields[1], reason) : throw new FormatException($"'{line}' is no entry under a reason.");
            }
        }
    }

    /// <summary>Gets the name of a case in the list of known differences: its font, language, settings and characters.</summary>
    internal static string KeyOf(ShapingExpectation expectation)
    {
        return $"{expectation.Font}\t{expectation.Language}\t{expectation.Settings}\t{Codes(expectation)}";
    }

    /// <summary>Reads the rows of a file.</summary>
    /// <exception cref="FormatException">A row does not have the fields of the format, or has no expectation.</exception>
    internal static IEnumerable<ShapingExpectation> Parse(string fileName, IEnumerable<string> lines)
    {
        int number = 0;
        foreach (string line in lines)
        {
            number++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            string[] texts = fields.Length == FieldCount ? [.. fields[5].Split('|').Select(ToText)] : [];
            if (texts.Length is not (1 or 3) || fields[6].Length == 0)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{fileName}({number}): a row has {FieldCount} fields, a text or a text between its context, and an expectation."));
            }

            bool hasContext = texts.Length == 3;
            yield return new ShapingExpectation(number, fields[0], fields[1], fields[2], fields[3], fields[4], hasContext ? texts[0] : string.Empty, hasContext ? texts[1] : texts[0], hasContext ? texts[2] : string.Empty, fields[6], fields[7]);
        }
    }

    /// <summary>Compares the shaper with an expectation.</summary>
    /// <returns><see langword="null"/> when they agree, else the case and, for each glyph that differs, what is expected and what the shaper gives.</returns>
    internal static string? Compare(ShapingExpectation expectation)
    {
        string[] actual = [.. Shape(expectation).Select(static glyph => glyph.ToString())];
        string[] expected = expectation.Expected.Split('|');
        if (expectation.Text.EnumerateRunes().Any(static rune => rune.Value is (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF)))
        {
            // PowerSharp keeps an invisible glyph for a variation selector that chose a glyph (chapter 12 section 6.10.1, step 7), the reference drops it.
            string invisible = Face(expectation.Font).TryGetGlyph(' ', out ushort space) ? space.ToString(CultureInfo.InvariantCulture) : "0";
            actual = [.. actual.Where(glyph => !IsInvisible(glyph, invisible))];
            expected = [.. expected.Where(glyph => !IsInvisible(glyph, invisible))];
        }

        if (actual.SequenceEqual(expected))
        {
            return null;
        }

        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"line {expectation.Line}, {expectation.Note}: {expectation.Font} {expectation.Script} {expectation.Language} {expectation.Direction} {expectation.Settings} {Codes(expectation)}");
        for (int i = 0; i < Math.Max(actual.Length, expected.Length); i++)
        {
            string wanted = i < expected.Length ? expected[i] : "(none)";
            string got = i < actual.Length ? actual[i] : "(none)";
            text.Append(CultureInfo.InvariantCulture, $"\n    {(wanted == got ? ' ' : '!')} glyph {i}: expected {wanted,-28} got {got}");
        }

        return text.ToString();
    }

    /// <summary>Shapes the text of an expectation with the settings of its row.</summary>
    internal static ExpectedGlyph[] Shape(ShapingExpectation expectation)
    {
        FontFace face = Face(expectation.Font);
        var features = new FeatureSettings();
        VariationCoordinates coordinates = default;
        foreach (string setting in expectation.Settings == "-" ? [] : expectation.Settings.Split(','))
        {
            switch (setting)
            {
                case "-liga":
                    features = features with { DisableLigatures = true };
                    break;
                case "-kern":
                    features = features with { KerningMinSize = Length.Zero };
                    break;
                case "+smcp":
                    features = features with { SmallCaps = true };
                    break;
                default:
                    string[] axis = setting.Split('=');
                    coordinates = face.Variations!.Normalize([.. face.Axes.Select(a => a.Tag.ToString() == axis[0] ? double.Parse(axis[1], CultureInfo.InvariantCulture) : a.Default)]);
                    break;
            }
        }

        bool vertical = expectation.Direction == "ttb";
        var request = new ShapingRequest(
            face,
            face.Metrics.UnitsPerEm,
            expectation.Direction == "rtl" ? TextDirection.RightToLeft : TextDirection.LeftToRight,
            ScriptTag.Parse(expectation.Script),
            expectation.Language == "-" ? LanguageSystemTag.Default : LanguageSystemTag.FromLanguage(expectation.Language),
            vertical,
            features)
        {
            Coordinates = coordinates,
        };
        ShapedText shaped = TextShaper.Shared.Shape(expectation.Before + expectation.Text + expectation.After, expectation.Before.Length, expectation.Text.Length, request);
        var glyphs = new ExpectedGlyph[shaped.GlyphCount];
        for (int i = 0; i < glyphs.Length; i++)
        {
            GlyphPosition position = shaped.Positions[i];
            if (vertical)
            {
                // PowerSharp places the vertical origin of the glyph at the pen, the files its horizontal origin.
                ushort glyph = shaped.GlyphIds[i];
                position = position with
                {
                    XOffset = position.XOffset - (face.GetGlyphMetrics(glyph).Advance / 2),
                    YOffset = position.YOffset - face.GetGlyphMetrics(glyph, vertical: true).OriginY,
                };
            }

            glyphs[i] = new ExpectedGlyph(shaped.GlyphIds[i], shaped.Clusters[i] - expectation.Before.Length, position);
        }

        return glyphs;
    }

    private static FontFace Face(string name)
    {
        return s_faces.GetOrAdd(name, static font => new Lazy<FontFace>(() => FontFace.Load(Corpus.Default.Get("public-web/" + font).ReadAllBytes())[0])).Value;
    }

    /// <summary>Tells whether a glyph of the format is the space glyph without advance or offset.</summary>
    private static bool IsInvisible(string glyph, string space)
    {
        return glyph.StartsWith(space + "=", StringComparison.Ordinal) && glyph.EndsWith("+0", StringComparison.Ordinal) && !glyph.Contains('@', StringComparison.Ordinal);
    }

    private static string ToText(string codes)
    {
        return string.Concat(codes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static code => char.ConvertFromUtf32(int.Parse(code, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture))));
    }

    private static string Codes(ShapingExpectation expectation)
    {
        string text = Format(expectation.Text);
        return expectation.Before.Length + expectation.After.Length == 0 ? text : $"{Format(expectation.Before)} [{text}] {Format(expectation.After)}";

        static string Format(string value)
        {
            return string.Join(' ', value.EnumerateRunes().Select(static rune => rune.Value.ToString("X4", CultureInfo.InvariantCulture)));
        }
    }
}
