// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Charts;

/// <summary>The effective formatting of the text of a chart element (spec 16 sections 6.1 and 6.3). It is a copy that no later change of the chart reaches.</summary>
internal sealed class ChartTextStyle
{
    private readonly RunProperties _run = new();
    private readonly TextSpacing? _lineSpacing;
    private readonly (double Size, bool IsBold, Fill Color, double Scale) _automatic;
    private readonly ChartTextFormat?[] _chain;

    /// <summary>Resolves the formatting: every property comes from the first of the formats that declares it, else from the defaults.</summary>
    /// <param name="size">The size when none declares one, in points.</param>
    /// <param name="bold">Whether the text is bold when none says so.</param>
    /// <param name="color">The color when none declares one.</param>
    /// <param name="chain">The formats, the closest first.</param>
    internal ChartTextStyle(double size, bool bold, Fill color, params ReadOnlySpan<ChartTextFormat?> chain)
        : this(size, bold, color, 1, chain)
    {
    }

    /// <summary>Resolves the formatting where the size is larger than the one that is declared further away than on the element.</summary>
    /// <param name="size">The size when none declares one, in points.</param>
    /// <param name="bold">Whether the text is bold when none says so.</param>
    /// <param name="color">The color when none declares one.</param>
    /// <param name="inheritedScale">What a size of another format than the first is multiplied with.</param>
    /// <param name="chain">The formats, the closest first.</param>
    internal ChartTextStyle(double size, bool bold, Fill color, double inheritedScale, params ReadOnlySpan<ChartTextFormat?> chain)
    {
        _automatic = (size, bold, color, inheritedScale);
        _chain = GetPresent(chain);
        for (int i = 0; i < chain.Length; i++)
        {
            if (chain[i] is not { } format)
            {
                continue;
            }

            if (i > 0 && _run.Size is null && format.DefaultRun.Size is { } inherited)
            {
                _run.Size = Length.FromPoints(inherited.ToPoints() * inheritedScale);
            }

            Complete(_run, format.DefaultRun);
            _lineSpacing ??= format.Paragraph.LineSpacing;
            Rotation ??= OrAutomatic(format.Body.Rotation);
            Direction ??= format.Body.VerticalType;
        }

        _run.Size ??= Length.FromPoints(size);
        _run.Bold ??= bold;
        _run.Italic ??= false;
        _run.Fill ??= color;
        _run.Latin ??= new TextFont("+mn-lt");
        _run.EastAsian ??= new TextFont("+mn-ea");
        _run.ComplexScript ??= new TextFont("+mn-cs");
    }

    /// <summary>Gets the declared rotation (<c>a:bodyPr/@rot</c>).</summary>
    internal Angle? Rotation { get; }

    /// <summary>Gets the declared direction (<c>a:bodyPr/@vert</c>).</summary>
    internal VerticalTextKind? Direction { get; }

    /// <summary>Gets the font size in points.</summary>
    internal double Size => _run.Size!.Value.ToPoints();

    internal bool IsBold => _run.Bold == true;

    internal Fill Color => _run.Fill!;

    // A format that a file does not have, and that nothing changed, adds nothing.
    private static ChartTextFormat?[] GetPresent(ReadOnlySpan<ChartTextFormat?> chain)
    {
        ChartTextFormat?[] present = [];
        for (int i = 0; i < chain.Length; i++)
        {
            if (chain[i] is { IsPresent: true } format)
            {
                if (present.Length == 0)
                {
                    present = new ChartTextFormat?[chain.Length];
                }

                present[i] = format;
            }
        }

        return present;
    }

    /// <summary>Finds styles that were made of the same formats, such as those of the labels of several series: texts with them have the same layout (NFR-CHR-005).</summary>
    internal static IEqualityComparer<ChartTextStyle> SourceComparer { get; } = EqualityComparer<ChartTextStyle>.Create(
        static (a, b) => ReferenceEquals(a, b) || (a is not null && b is not null && a._automatic.Equals(b._automatic) && a._chain.AsSpan().SequenceEqual(b._chain)),
        static style => HashCode.Combine(style._automatic.Size, style._automatic.IsBold, style._automatic.Scale, style._chain.Length));

    /// <summary>Gets a rotation, or <see langword="null"/> for the value of -1000 degrees, which files have for an automatic one.</summary>
    internal static Angle? OrAutomatic(Angle? rotation)
    {
        return rotation is { Degrees: <= -999 } ? null : rotation;
    }

    /// <summary>Gives a paragraph the formatting where it declares none itself, and the paragraph settings of a chart, which are not those of a slide.</summary>
    internal void ApplyTo(Paragraph paragraph, TextAlignment alignment)
    {
        ParagraphProperties properties = paragraph.Properties;
        RunProperties? defaults = properties.DefaultRunPropertiesOrNull;
        foreach (InlineItem item in paragraph.Items)
        {
            if (item switch { Run run => run.Properties, TextField field => field.Properties, LineBreak lineBreak => lineBreak.Properties, _ => null } is { } target)
            {
                Apply(target, defaults);
            }
        }

        Apply(paragraph.EndProperties, defaults);
        properties.Alignment ??= alignment;
        properties.LineSpacing ??= _lineSpacing ?? TextSpacing.FromPercent(Ratio.One);
        properties.SpaceBefore ??= TextSpacing.FromPoints(Length.Zero);
        properties.SpaceAfter ??= TextSpacing.FromPoints(Length.Zero);
        properties.MarginLeft ??= Length.Zero;
        properties.MarginRight ??= Length.Zero;
        properties.Indent ??= Length.Zero;
        properties.Bullet ??= new Bullet.None();
    }

    private void Apply(RunProperties target, RunProperties? defaults)
    {
        if (defaults is not null)
        {
            Complete(target, defaults);
        }

        Complete(target, _run);
    }

    /// <summary>Sets what a run does not declare.</summary>
    private static void Complete(RunProperties target, RunProperties source)
    {
        target.Size ??= source.Size;
        target.Bold ??= source.Bold;
        target.Italic ??= source.Italic;
        target.Fill ??= source.Fill;
        target.Outline ??= source.Outline;
        target.Effects ??= source.Effects;
        target.UnderlineLine ??= source.UnderlineLine;
        target.UnderlineFill ??= source.UnderlineFill;
        target.Spacing ??= source.Spacing;
        target.KerningMinSize ??= source.KerningMinSize;
        target.Latin ??= source.Latin;
        target.EastAsian ??= source.EastAsian;
        target.ComplexScript ??= source.ComplexScript;
        target.Symbol ??= source.Symbol;
        target.Highlight ??= source.Highlight;
        target.RightToLeft ??= source.RightToLeft;
        if (target.Underline is null && source.Underline is not TextUnderline.Unknown)
        {
            target.Underline = source.Underline;
        }

        if (target.Strike is null && source.Strike is not TextStrike.Unknown)
        {
            target.Strike = source.Strike;
        }

        if (target.Caps is null && source.Caps is not TextCaps.Unknown)
        {
            target.Caps = source.Caps;
        }

        if (target.Baseline is null)
        {
            target.SetBaselineFromFile(source.Baseline);
        }

        if (target.Language is null)
        {
            target.SetLanguageFromFile(source.Language);
        }
    }
}

/// <summary>A text of a chart with its effective formatting, plain or rich.</summary>
internal sealed class ChartTextInput
{
    private readonly TextBody? _rich;

    internal ChartTextInput(string text, ChartTextStyle style)
    {
        Text = text;
        Style = style;
    }

    /// <summary>Takes a copy of a rich text.</summary>
    internal ChartTextInput(TextBody rich, ChartTextStyle style)
        : this(rich.GetPlainText(), style)
    {
        _rich = rich.Clone();
    }

    internal string Text { get; }

    /// <summary>Gets a value indicating whether the text has runs of its own.</summary>
    internal bool IsRich => _rich is not null;

    /// <summary>Gets the formats of the text: those of its runs, or its only one.</summary>
    internal IEnumerable<(double Size, bool IsBold, Fill Color)> GetFormats()
    {
        if (!IsRich)
        {
            return [(Style.Size, Style.IsBold, Style.Color)];
        }

        return CreateBody(wraps: false).Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<Run>().Where(static run => !string.IsNullOrWhiteSpace(run.Text))
            .Select(static run => (run.Properties.Size!.Value.ToPoints(), run.Properties.Bold == true, run.Properties.Fill!));
    }

    internal ChartTextStyle Style { get; }

    /// <summary>Gets or sets a value indicating whether the text is the title of the chart or of an axis, whose lines are higher.</summary>
    internal bool IsTitle { get; set; }

    /// <summary>Gets the alignment of paragraphs without one of their own.</summary>
    internal TextAlignment Alignment { get; init; } = TextAlignment.Center;

    /// <summary>Gets the clockwise rotation in degrees: the declared one, and a quarter turn for the directions that only turn the lines.</summary>
    internal double RotationDegrees
    {
        get
        {
            double rotation = (ChartTextStyle.OrAutomatic(_rich?.Properties.Rotation) ?? Style.Rotation)?.Degrees ?? 0;
            return Direction switch
            {
                VerticalTextKind.Vertical => rotation + 90,
                VerticalTextKind.Vertical270 => rotation - 90,
                _ => rotation,
            };
        }
    }

    /// <summary>Gets a value indicating whether the file declares a rotation, also one of 0.</summary>
    internal bool HasRotation => (ChartTextStyle.OrAutomatic(_rich?.Properties.Rotation) ?? Style.Rotation) is not null || Direction is not null;

    private VerticalTextKind? Direction => _rich?.Properties.VerticalType ?? Style.Direction;

    /// <summary>Makes a new text body for the layout engine. Its box has no insets, and the rotation is left to who draws it.</summary>
    /// <param name="wraps">Whether lines break at the width of the box.</param>
    internal TextBody CreateBody(bool wraps)
    {
        TextBody body;
        if (_rich is not null)
        {
            body = _rich.Clone();
        }
        else
        {
            body = new TextBody();
            string[] lines = Text.ReplaceLineEndings("\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                Paragraph paragraph = i < body.Paragraphs.Count ? body.Paragraphs[i] : body.AddParagraph();
                if (lines[i].Length > 0)
                {
                    _ = paragraph.AppendRun(lines[i]);
                }
            }
        }

        foreach (Paragraph paragraph in body.Paragraphs.ToArray())
        {
            Style.ApplyTo(paragraph, Alignment);
        }

        TextBodyProperties box = body.Properties;
        box.InsetLeft = box.InsetTop = box.InsetRight = box.InsetBottom = Length.Zero;
        box.Rotation = Angle.Zero;
        box.VerticalType = Direction is null or VerticalTextKind.Vertical or VerticalTextKind.Vertical270 or VerticalTextKind.Unknown ? VerticalTextKind.Horizontal : Direction;
        box.Wrap = wraps ? TextWrapping.Square : TextWrapping.None;
        box.Anchor = TextAnchor.Top;
        box.AnchorCenter = false;
        box.Autofit = new Autofit.None();
        box.Upright = false;
        box.ColumnCount = 1;
        box.VerticalOverflow = TextVerticalOverflow.Overflow;
        box.HorizontalOverflow = TextHorizontalOverflow.Overflow;
        return body;
    }
}
