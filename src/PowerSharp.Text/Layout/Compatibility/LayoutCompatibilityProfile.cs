// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text.Json;

namespace PowerSharp.Text.Layout;

/// <summary>Where the height of a line comes from (chapter 12 section 6.11.2).</summary>
internal enum LineMetricsModel
{
    /// <summary>A line is a fixed multiple of its largest font size, which the ascent and descent of the fonts share. PowerPoint does this.</summary>
    NormalizedFontHeight = 0,

    /// <summary>A line is as high as the largest ascent and the largest descent of its fonts.</summary>
    FontAscentAndDescent = 1,

    /// <summary>As <see cref="FontAscentAndDescent"/>, with the external leading of the fonts above the text. PowerPoint does this in the titles of charts (measured with Arial and Calibri).</summary>
    FontHeightAndLeading = 2,
}

/// <summary>How high the cell of a horizontal group of digits in vertical text is.</summary>
internal enum TateChuYokoCell
{
    /// <summary>The typographic ascent, descent and line gap of the face. PowerPoint does this.</summary>
    TypographicLineHeight = 0,

    /// <summary>One em.</summary>
    Em = 1,
}

/// <summary>
/// The set of constants and rules that text layout follows where fonts and standards leave a choice (chapter 12 section 6.21):
/// <see cref="PowerPoint"/> places text where PowerPoint places it, <see cref="Typographic"/> follows the fonts.
/// </summary>
public sealed record LayoutCompatibility
{
    private const string ResourceName = "PowerSharp.Text.Layout.Compatibility.PowerPoint.json";

    private LayoutCompatibility()
    {
    }

    /// <summary>Gets the profile that places text like PowerPoint; it is the default.</summary>
    public static LayoutCompatibility PowerPoint { get; } = Load();

    /// <summary>
    /// Gets the profile that follows the fonts and the typographic rules: line heights from the ascent and descent of the fonts, script
    /// baselines from their <c>BASE</c> tables, line breaks of UAX #14, and justification that leaves the lines before line breaks as they are.
    /// </summary>
    public static LayoutCompatibility Typographic { get; } = PowerPoint with
    {
        LineMetrics = LineMetricsModel.FontAscentAndDescent,
        LineBreakBehavior = LineBreakBehavior.Unicode,
        Rules = TextLayoutRules.Specification,
        LineEndMarkHasMetrics = false,
        UseBaseTable = true,
        JustifyLinesBeforeBreaks = false,
        JustifyLastLineWithHangingPunctuation = false,
        JustifyLowLikeJustify = true,
        JustifySpaceFill = 0,
        DistributeComplexScripts = true,
        TateChuYokoDigits = 4,
        TateChuYokoCell = TateChuYokoCell.Em,
        SimpleScriptLigatures = true,
    };

    /// <summary>
    /// Gets the profile that places the text of charts like PowerPoint: as <see cref="PowerPoint"/>, but a line is as high as the ascent and the
    /// descent of its font, which PowerPoint does in charts only.
    /// </summary>
    public static LayoutCompatibility PowerPointCharts { get; } = PowerPoint with { LineMetrics = LineMetricsModel.FontAscentAndDescent };

    /// <summary>Gets the profile that places the text of the titles of charts and axes like PowerPoint: as <see cref="PowerPointCharts"/>, with the external leading of the font above each line.</summary>
    public static LayoutCompatibility PowerPointChartTitles { get; } = PowerPoint with { LineMetrics = LineMetricsModel.FontHeightAndLeading };

    /// <summary>Gets where the height of a line comes from (<c>LineMetricsSource</c>).</summary>
    internal LineMetricsModel LineMetrics { get; init; }

    /// <summary>Gets the height of a line at 100 % spacing as a multiple of the largest font size.</summary>
    internal double SingleLineHeight { get; init; }

    /// <summary>Gets the part of a line box above the baseline when the descent of the fonts does not need more (<c>PercentSpacingPlacement</c>, <c>ExactSpacingBaseline</c>).</summary>
    internal double BaselineFraction { get; init; }

    /// <summary>Gets a value indicating whether the font of the line break or paragraph mark at the end of a line takes part in its metrics.</summary>
    internal bool LineEndMarkHasMetrics { get; init; }

    /// <summary>Gets a value indicating whether the baselines of scripts come from the <c>BASE</c> table.</summary>
    internal bool UseBaseTable { get; init; }

    /// <summary>Gets a value indicating whether the space before the first and after the last paragraph needs <c>spcFirstLastPara</c>; else it always counts.</summary>
    internal bool HonorSpaceFirstLastParagraph { get; init; }

    /// <summary>Gets the anchor that <c>just</c> and <c>dist</c> are.</summary>
    internal LayoutAnchor AnchorJustDist { get; init; }

    /// <summary>Gets where lines may break.</summary>
    internal LineBreakBehavior LineBreakBehavior { get; init; }

    /// <summary>Gets whose rules tabs, indents, bullets and equal character heights follow.</summary>
    internal TextLayoutRules Rules { get; init; }

    /// <summary>Gets a value indicating whether lines that end with a line break are justified.</summary>
    internal bool JustifyLinesBeforeBreaks { get; init; }

    /// <summary>Gets a value indicating whether the last line of a paragraph is justified when punctuation hangs at its end.</summary>
    internal bool JustifyLastLineWithHangingPunctuation { get; init; }

    /// <summary>Gets a value indicating whether <c>justLow</c> also opens gaps between ideographs, like <c>just</c>; else it widens spaces only.</summary>
    internal bool JustifyLowLikeJustify { get; init; }

    /// <summary>Gets the width in ems that spaces grow to before other gaps grow in a justified line; 0 for no such step.</summary>
    internal double JustifySpaceFill { get; init; }

    /// <summary>Gets a value indicating whether <c>dist</c> opens gaps between the letters of complex scripts.</summary>
    internal bool DistributeComplexScripts { get; init; }

    /// <summary>Gets how many digits stand side by side in one cell of vertical text.</summary>
    internal int TateChuYokoDigits { get; init; }

    /// <summary>Gets how high such a cell is.</summary>
    internal TateChuYokoCell TateChuYokoCell { get; init; }

    /// <summary>
    /// Gets a value indicating whether the optional ligatures (<c>liga</c>, <c>clig</c>) of scripts without a shaper of their own, such as Latin,
    /// Greek and Cyrillic, are on. PowerPoint draws "fi" and "ti" as two letters in every font.
    /// </summary>
    internal bool SimpleScriptLigatures { get; init; }

    /// <summary>Gets the height of the cell of a stacked character as a multiple of the ascent and descent of its font.</summary>
    internal double StackedCellHeight { get; init; }

    private static LayoutCompatibility Load()
    {
        using Stream stream = typeof(LayoutCompatibility).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(ResourceName);
        using var document = JsonDocument.Parse(stream);
        JsonElement root = document.RootElement;
        return new LayoutCompatibility
        {
            LineMetrics = Enum.Parse<LineMetricsModel>(root.GetProperty(nameof(LineMetrics)).GetString()!),
            SingleLineHeight = root.GetProperty(nameof(SingleLineHeight)).GetDouble(),
            BaselineFraction = root.GetProperty(nameof(BaselineFraction)).GetDouble(),
            LineEndMarkHasMetrics = root.GetProperty(nameof(LineEndMarkHasMetrics)).GetBoolean(),
            UseBaseTable = root.GetProperty(nameof(UseBaseTable)).GetBoolean(),
            HonorSpaceFirstLastParagraph = root.GetProperty(nameof(HonorSpaceFirstLastParagraph)).GetBoolean(),
            AnchorJustDist = Enum.Parse<LayoutAnchor>(root.GetProperty(nameof(AnchorJustDist)).GetString()!),
            LineBreakBehavior = Enum.Parse<LineBreakBehavior>(root.GetProperty(nameof(LineBreakBehavior)).GetString()!),
            Rules = Enum.Parse<TextLayoutRules>(root.GetProperty(nameof(Rules)).GetString()!),
            JustifyLinesBeforeBreaks = root.GetProperty(nameof(JustifyLinesBeforeBreaks)).GetBoolean(),
            JustifyLastLineWithHangingPunctuation = root.GetProperty(nameof(JustifyLastLineWithHangingPunctuation)).GetBoolean(),
            JustifyLowLikeJustify = root.GetProperty(nameof(JustifyLowLikeJustify)).GetBoolean(),
            JustifySpaceFill = root.GetProperty(nameof(JustifySpaceFill)).GetDouble(),
            DistributeComplexScripts = root.GetProperty(nameof(DistributeComplexScripts)).GetBoolean(),
            TateChuYokoDigits = root.GetProperty(nameof(TateChuYokoDigits)).GetInt32(),
            TateChuYokoCell = Enum.Parse<TateChuYokoCell>(root.GetProperty(nameof(TateChuYokoCell)).GetString()!),
            SimpleScriptLigatures = root.GetProperty(nameof(SimpleScriptLigatures)).GetBoolean(),
            StackedCellHeight = root.GetProperty(nameof(StackedCellHeight)).GetDouble(),
        };
    }
}
