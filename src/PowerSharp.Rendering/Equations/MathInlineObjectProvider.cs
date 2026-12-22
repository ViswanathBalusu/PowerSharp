// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// Measures equations as inline objects of the text layout (chapter 12 FR-LYT-207; chapter 19 FR-MTH-188, FR-MTH-189, RR-MTH-007, RR-MTH-008). Inline math
/// stands on the text baseline with the ascent and descent of its box; display math is as wide as its paragraph and holds its zones by their justification.
/// </summary>
/// <remarks>
/// A zone is laid out from its runs, with the spacing between atoms of §6.6.2. The structures have no layout of their own before S19.14: until then
/// their arguments stand side by side, which gives the text of the equation a size but not its shape.
/// </remarks>
internal sealed class MathInlineObjectProvider : IInlineObjectMeasurer
{
    private readonly Func<FontRequest, MathFontSelection> _select;
    private readonly IFontProvider? _fonts;
    private readonly MathLayoutCache _cache = new();

    /// <summary>Initializes a provider over fonts.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="reporter">Receives the diagnostics of the choice of the math font, or <see langword="null"/>.</param>
    public MathInlineObjectProvider(IFontProvider fonts, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        var selector = new MathFontSelector(fonts, reporter: reporter);
        _select = request => selector.Select(request);
        _fonts = fonts;
    }

    /// <summary>Initializes a provider over a choice of math fonts, without a cache.</summary>
    /// <param name="select">Chooses the fonts for the typeface of a math run.</param>
    public MathInlineObjectProvider(Func<FontRequest, MathFontSelection> select)
    {
        ArgumentNullException.ThrowIfNull(select);
        _select = select;
    }

    /// <inheritdoc/>
    public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding)
    {
        return Measure(item, surrounding, 0);
    }

    /// <inheritdoc/>
    public InlineObjectMetrics Measure(InlineItem item, EffectiveRunProperties surrounding, float availableWidthPt)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(surrounding);
        if (item is not MathItem math)
        {
            return default;
        }

        MathLayoutBox box = Layout(math, (float)surrounding.Size.ToPoints(), availableWidthPt);
        return new InlineObjectMetrics(box.Width, box.Ascent, box.Descent);
    }

    /// <summary>Lays out an equation.</summary>
    /// <param name="item">The equation.</param>
    /// <param name="fontSizePt">The size of the text around it, which a math run without a size of its own takes.</param>
    /// <param name="availableWidthPt">The width of the lines of the paragraph, which display math fills.</param>
    /// <returns>The box. The origin is the left end of the baseline of the first line.</returns>
    public MathLayoutBox Layout(MathItem item, float fontSizePt, float availableWidthPt)
    {
        ArgumentNullException.ThrowIfNull(item);
        int variant = item.IsDisplay ? BitConverter.SingleToInt32Bits(availableWidthPt) : 0;
        return _fonts is not null && MathLayoutCacheKey.TryCreate(item, fontSizePt, _fonts, variant, out MathLayoutCacheKey key)
            ? _cache.GetOrCreate(key, () => Build(item, fontSizePt, availableWidthPt))
            : Build(item, fontSizePt, availableWidthPt);
    }

    private MathLayoutBox Build(MathItem item, float fontSizePt, float availableWidthPt)
    {
        MathZone? first = item.Content as MathZone ?? (item.Content is MathParagraph { Zones.Count: > 0 } display ? display.Zones[0] : null);
        string family = first is null ? MathRun.DefaultMathFont : FamilyOf(first.Nodes) ?? MathRun.DefaultMathFont;
        MathFontSelection font = _select(new FontRequest(family));
        if (item.Content is not MathParagraph paragraph)
        {
            return LayoutNodes(((MathZone)item.Content).Nodes, font, fontSizePt, MathLayoutEngine.GetZoneStyle(isDisplay: false));
        }

        var zones = new MathLayoutBox[paragraph.Zones.Count];
        for (int i = 0; i < zones.Length; i++)
        {
            zones[i] = LayoutNodes(paragraph.Zones[i].Nodes, font, fontSizePt, MathLayoutEngine.GetZoneStyle(isDisplay: true));
        }

        return DisplayMathLayout.Layout(zones, paragraph.EffectiveJustification, availableWidthPt);
    }

    // The typeface of the first math run that names one; a theme reference counts as none.
    private static string? FamilyOf(IReadOnlyList<MathNode> nodes)
    {
        var arguments = new List<MathArgument>();
        foreach (MathNode node in nodes)
        {
            if (node is MathRun run)
            {
                if (run.DrawingProperties?.Latin?.Typeface is { Length: > 0 } typeface && typeface[0] != '+')
                {
                    return typeface;
                }

                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                if (FamilyOf(argument.Nodes) is { } inner)
                {
                    return inner;
                }
            }
        }

        return null;
    }

    // The nodes of a zone or an argument side by side on one baseline, with the spacing of their atom classes. The nesting limit of the model bounds the recursion.
    private static MathLayoutBox LayoutNodes(IReadOnlyList<MathNode> nodes, MathFontSelection font, float baseSizePt, MathStyleLevel style)
    {
        var classes = new List<MathAtomClass>();
        var boxes = new List<MathLayoutBox>();
        var sizes = new List<float>();
        var tokens = new List<AtomToken>();
        var arguments = new List<MathArgument>();
        foreach (MathNode node in nodes)
        {
            if (node is MathRun run)
            {
                float size = MathLayoutEngine.GetFontSize(run.DrawingProperties?.Size is { } declared ? (float)declared.ToPoints() : baseSizePt, style, font.Math);
                MathRunProperties properties = run.Properties;
                tokens.Clear();
                AtomSpacing.Tokenize(run.Text, properties.EffectiveNormalText, isFunctionName: false, classes.Count > 0 ? classes[^1] : null, tokens);
                foreach (AtomToken token in tokens)
                {
                    string text = run.Text.Substring(token.Start, token.Length);
                    classes.Add(token.AtomClass);
                    boxes.Add(MathRunLayout.Layout(text, properties.Script, properties.Style, properties.EffectiveNormalText, font, size).Box);
                    sizes.Add(size);
                }

                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            var parts = new MathLayoutBox[arguments.Count];
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = LayoutNodes(arguments[i].Nodes, font, baseSizePt, style.WithArgumentSize(arguments[i].EffectiveArgumentSize));
            }

            classes.Add(AtomSpacing.GetNodeClass(node));
            boxes.Add(InARow(parts, null));
            sizes.Add(MathLayoutEngine.GetFontSize(baseSizePt, style, font.Math));
        }

        MathAtomClass[] reclassed = [.. classes];
        AtomSpacing.ReclassifyBinaryOperators(reclassed);
        float[] gaps = new float[boxes.Count];
        for (int i = 1; i < gaps.Length; i++)
        {
            gaps[i] = AtomSpacing.GetSpacing(reclassed[i - 1], reclassed[i], style, sizes[i]);
        }

        return InARow(boxes, gaps);
    }

    private static MathLayoutBox InARow(IReadOnlyList<MathLayoutBox> boxes, float[]? gaps)
    {
        if (boxes.Count == 0)
        {
            return MathLayoutBox.Empty;
        }

        var children = new MathPositionedBox[boxes.Count];
        float x = 0;
        float ascent = float.MinValue;
        float descent = float.MinValue;
        for (int i = 0; i < children.Length; i++)
        {
            x += gaps?[i] ?? 0;
            children[i] = new MathPositionedBox(x, 0, boxes[i]);
            x += boxes[i].Width;
            ascent = Math.Max(ascent, boxes[i].Ascent);
            descent = Math.Max(descent, boxes[i].Descent);
        }

        return new MathLayoutBox(Math.Max(0, x), ascent, descent, boxes[^1].ItalicCorrection, children);
    }
}
