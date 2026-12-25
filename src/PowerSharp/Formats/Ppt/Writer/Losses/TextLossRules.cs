// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>
/// The run formatting that PPT cannot hold: the fill of the text other than a solid color, the text outline and the text effects (FR-PPT-353).
/// </summary>
[Flags]
internal enum PptRunExtras
{
    /// <summary>The run declares none of them.</summary>
    None = 0,

    /// <summary>A gradient fill of the text: PPT holds only a solid color.</summary>
    GradientFill = 1,

    /// <summary>A picture fill of the text.</summary>
    PictureFill = 2,

    /// <summary>A pattern fill of the text.</summary>
    PatternFill = 4,

    /// <summary>A text outline (<c>a:ln</c> of the run properties).</summary>
    Outline = 8,

    /// <summary>Text effects (<c>a:effectLst</c> or <c>a:effectDag</c> of the run properties).</summary>
    Effects = 16,
}

/// <summary>
/// Where the text loss rules read the fill, outline and effects of runs from; <see cref="Model"/> reads the text model.
/// </summary>
internal interface IPptRunExtrasSource
{
    /// <summary>Gets the declared fill kind, outline and effects of a set of run properties.</summary>
    /// <param name="properties">The run properties.</param>
    /// <returns>The flags of the declared values; <see cref="PptRunExtras.None"/> when it declares none.</returns>
    PptRunExtras GetExtras(RunProperties properties);

    /// <summary>The source that reads the run properties. An outer shadow is no loss, because PPT has a shadow of characters.</summary>
    internal static IPptRunExtrasSource Model { get; } = new ModelRunExtras();

    private sealed class ModelRunExtras : IPptRunExtrasSource
    {
        public PptRunExtras GetExtras(RunProperties properties)
        {
            ArgumentNullException.ThrowIfNull(properties);
            PptRunExtras extras = properties.Fill switch
            {
                GradientFill => PptRunExtras.GradientFill,
                PictureFill => PptRunExtras.PictureFill,
                PatternFill => PptRunExtras.PatternFill,
                _ => PptRunExtras.None,
            };
            if (properties.Outline is { Fill: not null and not NoFill })
            {
                extras |= PptRunExtras.Outline;
            }

            return properties.Effects switch
            {
                null => extras,
                EffectList list when (list with { OuterShadow = null }).IsEmpty => extras,
                _ => extras | PptRunExtras.Effects,
            };
        }
    }
}

/// <summary>
/// The loss rules of text (spec 22 section 4.16, FR-PPT-352, FR-PPT-353; SR-PPT-003): paragraph levels beyond PPT's five, font sizes that are
/// not whole points, and the run properties that have no binary equivalent. The rule looks at every shape that holds a text body, reports
/// one loss per code and feature for the shape, and counts in <see cref="ConversionLoss.Occurrences"/> the paragraphs or the runs that have it.
/// </summary>
/// <remarks>
/// <para>
/// PPT holds five paragraph levels, so the levels 6 to 9 (model levels 5 to 8) are written as level 5 and reported as <c>PS2240</c> with
/// the feature <c>text.level</c>; the round-trip text styles keep the original levels (FR-PPT-352). A size that is not a whole point is written
/// rounded to the nearest point and reported as <c>PS2240</c> with the feature <c>text.fontSize</c> only when it changes (SR-PPT-003).
/// </para>
/// <para>
/// The other run properties are <c>PS2250</c>: <c>text.highlight</c>, <c>text.outline</c>, <c>text.effect</c>, <c>text.spacing</c>,
/// <c>text.kerning</c> and <c>text.caps</c> are dropped; <c>text.fill.gradient</c>, <c>text.fill.picture</c>, <c>text.fill.pattern</c>,
/// <c>text.underline</c> and <c>text.baseline</c> are approximated or clamped (FR-PPT-353). [MS-PPT] has no strikethrough at all, so <c>text.strike</c> and
/// <c>text.strike.double</c> are dropped. The runs, fields and line
/// breaks of the body and the default run properties of its list style are examined; inherited values are not, because the chain they come from
/// is a page, and the writer reads them from there.
/// </para>
/// <para>
/// The binary character-formatting record of [MS-PPT] has no character spacing or kerning, so every declared spacing other than zero is lost and
/// every declared kerning minimum is noted (information level, because PowerPoint writes it on nearly every master). The spec does not name a
/// binary range for them (FR-PPT-353 says "beyond the binary range"); this is the default chosen.
/// </para>
/// <para>
/// The margins, the indent and the tab stops are in the ruler of a text, one margin and indent for each level and one set of tab stops for all. Paragraphs with other values than the first
/// one of their level are <c>PS2250</c> with <c>text.margin</c>, and those with other tab stops than the first one with <c>text.tabs</c>.
/// </para>
/// <para>
/// WordArt keeps the fill, the outline and the effects of its letters, because they are those of the shape in the file, and the shape also has properties for the spacing, kerning, small
/// capitals and a strikethrough of its text (<see cref="WordArtPropertyWriter"/>).
/// </para>
/// </remarks>
internal sealed class TextLossRules : IPptLossRule
{
    private const int FirstClampedLevel = 5;
    private const int MaxLevel = 8;
    private const int BaselineLimitUnits = Ratio.UnitsPerWhole;

    private static readonly Feature[] s_features = BuildFeatures();

    private readonly IPptRunExtrasSource _extras;

    /// <summary>Initializes the rules for the text model.</summary>
    internal TextLossRules()
        : this(IPptRunExtrasSource.Model)
    {
    }

    /// <summary>Initializes the rules with another source of the fill, outline and effects of runs.</summary>
    /// <param name="extras">The source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="extras"/> is <see langword="null"/>.</exception>
    internal TextLossRules(IPptRunExtrasSource extras)
    {
        ArgumentNullException.ThrowIfNull(extras);
        _extras = extras;
    }

    private enum Id
    {
        Level,
        FontSize,
        Highlight,
        FillGradient,
        FillPicture,
        FillPattern,
        Outline,
        Effects,
        Spacing,
        Kerning,
        Caps,
        Strike,
        DoubleStrike,
        Underline,
        Baseline,
        Margin,
        Tabs,
    }

    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (element is Shape and ITextBodyOwner { TextBody: { } body })
        {
            PlanBody(body, recorder);
        }
    }

    /// <summary>
    /// Plans one text body: the shape's, or later a table cell's (T22.22.05). The losses go to the current element of the recorder.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="recorder">The recorder.</param>
    internal void PlanBody(TextBody body, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(recorder);
        Span<int> counts = stackalloc int[s_features.Length];
        bool isWordArt = body.Properties is { FromWordArt: true, Warp: not null };
        CountRuler(body, counts);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (paragraph.Level >= FirstClampedLevel)
            {
                counts[(int)Id.Level]++;
            }

            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        Count(run.Properties, isWordArt, counts);
                        break;
                    case TextField field:
                        Count(field.Properties, isWordArt, counts);
                        break;
                    case LineBreak lineBreak:
                        Count(lineBreak.Properties, isWordArt, counts);
                        break;
                }
            }
        }

        ListStyle styles = body.ListStyle;
        CountLevel(styles.DefaultLevel, isWordArt, counts);
        for (int level = 0; level <= MaxLevel; level++)
        {
            CountLevel(styles.GetLevel(level), isWordArt, counts);
        }

        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] > 0)
            {
                Feature feature = s_features[i];
                recorder.Report(feature.Code, feature.Kind, feature.Severity, feature.Key, feature.Action, counts[i]);
            }
        }
    }

    private void CountLevel(ParagraphProperties? level, bool isWordArt, Span<int> counts)
    {
        if (level?.DefaultRunPropertiesOrNull is { } run)
        {
            Count(run, isWordArt, counts);
        }
    }

    // The writer takes the first paragraph of a level for its margins, and the first one of all for the tab stops.
    private static void CountRuler(TextBody body, Span<int> counts)
    {
        if (body.Paragraphs.Count < 2)
        {
            return;
        }

        Span<(long Left, long Indent)> margins = stackalloc (long, long)[FirstClampedLevel];
        int known = 0;
        IReadOnlyList<TabStop>? tabs = null;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            EffectiveParagraphProperties values = paragraph.GetEffective();
            int level = Math.Clamp(paragraph.Level, 0, FirstClampedLevel - 1);
            (long, long) margin = (MasterUnits.FromLength(values.MarginLeft), MasterUnits.FromLength(values.Indent));
            if ((known & (1 << level)) == 0)
            {
                margins[level] = margin;
                known |= 1 << level;
            }
            else if (margins[level] != margin)
            {
                counts[(int)Id.Margin]++;
            }

            if (tabs is null)
            {
                tabs = values.TabStops;
            }
            else if (!tabs.SequenceEqual(values.TabStops))
            {
                counts[(int)Id.Tabs]++;
            }
        }
    }

    private void Count(RunProperties properties, bool isWordArt, Span<int> counts)
    {
        if (properties.Size is { } size && size.Emu % Length.EmuPerPoint != 0)
        {
            counts[(int)Id.FontSize]++;
        }

        if (properties.Highlight is not null)
        {
            counts[(int)Id.Highlight]++;
        }

        PptRunExtras extras = isWordArt ? PptRunExtras.None : _extras.GetExtras(properties);
        CountIf(extras, PptRunExtras.GradientFill, Id.FillGradient, counts);
        CountIf(extras, PptRunExtras.PictureFill, Id.FillPicture, counts);
        CountIf(extras, PptRunExtras.PatternFill, Id.FillPattern, counts);
        CountIf(extras, PptRunExtras.Outline, Id.Outline, counts);
        CountIf(extras, PptRunExtras.Effects, Id.Effects, counts);

        if (!isWordArt && properties.Spacing is { } spacing && spacing.Emu != 0)
        {
            counts[(int)Id.Spacing]++;
        }

        if (!isWordArt && properties.KerningMinSize is not null)
        {
            counts[(int)Id.Kerning]++;
        }

        if (properties.Caps is { } caps && caps != TextCaps.None && !(isWordArt && caps == TextCaps.Small))
        {
            counts[(int)Id.Caps]++;
        }

        if (properties.Strike == TextStrike.Double)
        {
            counts[(int)Id.DoubleStrike]++;
        }
        else if (!isWordArt && properties.Strike == TextStrike.Single)
        {
            counts[(int)Id.Strike]++;
        }

        if (properties.Underline is { } underline && underline != TextUnderline.None && underline != TextUnderline.Single)
        {
            counts[(int)Id.Underline]++;
        }

        if (properties.Baseline is { } baseline && (baseline.Units > BaselineLimitUnits || baseline.Units < -BaselineLimitUnits))
        {
            counts[(int)Id.Baseline]++;
        }
    }

    private static void CountIf(PptRunExtras extras, PptRunExtras flag, Id id, Span<int> counts)
    {
        if ((extras & flag) != 0)
        {
            counts[(int)id]++;
        }
    }

    private static Feature[] BuildFeatures()
    {
        const string Clamp = "PS2240";
        const string Text = "PS2250";
        const string Omitted = "omitted";
        const string NoStrike = "omitted: the format has no strikethrough";
        var features = new Feature[Enum.GetValues<Id>().Length];
        features[(int)Id.Level] = new(Clamp, ConversionLossKind.Clamped, LossSeverity.Info, "text.level", "written as level 5");
        features[(int)Id.FontSize] = new(Clamp, ConversionLossKind.Clamped, LossSeverity.Info, "text.fontSize", "rounded to a whole point");
        features[(int)Id.Highlight] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.highlight", Omitted);
        features[(int)Id.FillGradient] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.gradient", "written as the color of the first stop");
        features[(int)Id.FillPicture] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.picture", "written as a solid color");
        features[(int)Id.FillPattern] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.fill.pattern", "written as the foreground color of the pattern");
        features[(int)Id.Outline] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.outline", Omitted);
        features[(int)Id.Effects] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.effect", Omitted);
        features[(int)Id.Spacing] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.spacing", Omitted);
        features[(int)Id.Kerning] = new(Text, ConversionLossKind.Dropped, LossSeverity.Info, "text.kerning", Omitted);
        features[(int)Id.Caps] = new(Text, ConversionLossKind.Dropped, LossSeverity.Major, "text.caps", Omitted);
        features[(int)Id.Strike] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.strike", NoStrike);
        features[(int)Id.DoubleStrike] = new(Text, ConversionLossKind.Dropped, LossSeverity.Minor, "text.strike.double", NoStrike);
        features[(int)Id.Underline] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.underline", "written as a single underline");
        features[(int)Id.Baseline] = new(Text, ConversionLossKind.Clamped, LossSeverity.Minor, "text.baseline", "limited to 100 % of the font size");
        features[(int)Id.Margin] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.margin", "written with the margin and indent of the first paragraph of the level");
        features[(int)Id.Tabs] = new(Text, ConversionLossKind.Approximated, LossSeverity.Minor, "text.tabs", "written with the tab stops of the first paragraph that has some");
        return features;
    }

    private readonly record struct Feature(string Code, ConversionLossKind Kind, LossSeverity Severity, string Key, string Action);
}
