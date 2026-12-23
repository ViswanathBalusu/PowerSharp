// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Charts;

/// <summary>A chart text after layout (T17.02.01).</summary>
/// <param name="Input">The text.</param>
/// <param name="Body">The body that was laid out.</param>
/// <param name="Source">The input of the layout.</param>
/// <param name="Layout">The layout.</param>
/// <param name="Lines">The box around the lines, before the rotation of the text.</param>
internal sealed record ChartTextBlock(ChartTextInput Input, TextBody Body, TextLayoutInput Source, TextLayout Layout, RectangleF Lines)
{
    internal int LineCount => Layout.Lines.Count;

    /// <summary>Gets the width of the lines, before the rotation.</summary>
    internal double TextWidth => Lines.Width;

    /// <summary>Gets the height of the lines, before the rotation.</summary>
    internal double TextHeight => Lines.Height;

    internal double LineHeight => LineCount > 0 ? TextHeight / LineCount : 0;

    /// <summary>Gets the clockwise rotation in degrees.</summary>
    internal double RotationDegrees { get; init; }

    /// <summary>Gets the width of the box around the rotated text.</summary>
    internal double Width => Extent(TextWidth, TextHeight);

    /// <summary>Gets the height of the box around the rotated text.</summary>
    internal double Height => Extent(TextHeight, TextWidth);

    /// <summary>Gets the size of a box that is larger than the text, around the rotated box.</summary>
    /// <param name="along">How much longer the box is than the lines.</param>
    /// <param name="across">How much higher the box is than the lines.</param>
    internal (double Width, double Height) GetBox(double along, double across)
    {
        return (Extent(TextWidth + along, TextHeight + across), Extent(TextHeight + across, TextWidth + along));
    }

    private double Extent(double along, double across)
    {
        // Quarter turns are exact.
        (double sine, double cosine) = (RotationDegrees % 180) switch
        {
            0 => (0.0, 1.0),
            90 or -90 => (1.0, 0.0),
            _ => Math.SinCos(RotationDegrees * Math.PI / 180),
        };
        return (Math.Abs(cosine) * along) + (Math.Abs(sine) * across);
    }
}

/// <summary>
/// Lays out the text of a chart with the paragraph engine of chapter 12 (T17.02.01, RR-CHR-005). A text is laid out once for each width, however often the
/// passes of the chart layout ask for it.
/// </summary>
internal sealed class ChartTextMeasurer
{
    private readonly ModelNode _owner;
    private readonly TextLayoutInputBuilder _inputs;
    private readonly Func<TextLayoutInput, TextLayout> _layOut;
    private readonly EffectiveTheme? _theme;
    private readonly Dictionary<(ChartTextInput Text, double Width, double? Rotation), ChartTextBlock> _blocks = [];
    private readonly Dictionary<(string Text, ChartTextStyle Style, TextAlignment Alignment), ChartTextInput> _labels = [];

    /// <summary>Creates a measurer.</summary>
    /// <param name="owner">The frame of the chart, which gives the theme and the language of the page.</param>
    /// <param name="inputs">Builds the inputs of the layouts. Who draws the text has to use the same one, as it knows the paints.</param>
    /// <param name="layOut">Lays out a text.</param>
    /// <param name="theme">The theme of the chart when it is not that of the page; it gives the fonts.</param>
    internal ChartTextMeasurer(ModelNode owner, TextLayoutInputBuilder inputs, Func<TextLayoutInput, TextLayout> layOut, EffectiveTheme? theme = null)
    {
        _theme = theme;
        _owner = owner;
        _inputs = inputs;
        _layOut = layOut;
    }

    /// <summary>Creates a measurer for a frame on a page.</summary>
    internal static ChartTextMeasurer Create(PageBuildState page, ModelNode owner, EffectiveTheme? theme = null)
    {
        TextLayoutOptions options = GetOptions(SessionFonts.LayoutOptions(page.Options));
        return new ChartTextMeasurer(owner, page.TextInputs, input => page.Request.Caches.TextLayouts.GetOrLayout(input, page.Snapshot.Fonts, options, page.CancellationToken), theme);
    }

    /// <summary>Creates a measurer without a page.</summary>
    internal static ChartTextMeasurer Create(IFontProvider fonts, ModelNode owner, CancellationToken ct = default)
    {
        TextLayoutOptions options = GetOptions(TextLayoutOptions.Default);
        return new ChartTextMeasurer(owner, new TextLayoutInputBuilder(), input => TextLayoutEngine.Layout(input, fonts, options, ct));
    }

    // A line of a chart is as high as its font, as measured in PowerPoint; a caller who chose other rules than those of PowerPoint keeps them.
    private static TextLayoutOptions GetOptions(TextLayoutOptions options)
    {
        return options.Compatibility == LayoutCompatibility.PowerPoint ? options with { Compatibility = LayoutCompatibility.PowerPointCharts } : options;
    }

    /// <summary>Lays out a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="maxWidth">The length at which lines break, before the rotation; infinity for none.</param>
    /// <param name="rotationDegrees">A rotation that replaces the declared one, or <see langword="null"/>.</param>
    internal ChartTextBlock Measure(ChartTextInput text, double maxWidth = double.PositiveInfinity, double? rotationDegrees = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_blocks.TryGetValue((text, maxWidth, rotationDegrees), out ChartTextBlock? known))
        {
            return known;
        }

        bool wraps = double.IsFinite(maxWidth);
        TextBody body = text.CreateBody(wraps);
        if (_theme is not null)
        {
            UseFonts(body, _theme);
        }

        // The shape connects the body with the theme of the page for the time of the drawing; the frame does not know it.
        var shape = new AutoShape();
        ((ITextBodyOwner)shape).SetTextBody(body);
        shape.AttachTo(_owner);
        TextLayoutInput input = _inputs.Build(body, new SizeF(wraps ? (float)Math.Max(maxWidth, 1) : 0, 0));
        TextLayout layout = _layOut(input);
        var block = new ChartTextBlock(text, body, input, layout, GetBounds(layout)) { RotationDegrees = rotationDegrees ?? text.RotationDegrees };
        _blocks.Add((text, maxWidth, rotationDegrees), block);
        return block;
    }

    /// <summary>Lays out a short text on one line, once for each text and formatting.</summary>
    internal ChartTextBlock MeasureLabel(string text, ChartTextStyle style, double rotationDegrees = 0, TextAlignment alignment = TextAlignment.Center)
    {
        if (!_labels.TryGetValue((text, style, alignment), out ChartTextInput? input))
        {
            input = new ChartTextInput(text, style) { Alignment = alignment };
            _labels.Add((text, style, alignment), input);
        }

        return Measure(input, rotationDegrees: rotationDegrees);
    }

    // The body is laid out on the page, so that the fonts of another theme are named in it.
    private static void UseFonts(TextBody body, EffectiveTheme theme)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                if (item switch { Run run => run.Properties, TextField field => field.Properties, LineBreak lineBreak => lineBreak.Properties, _ => null } is { } target)
                {
                    Use(target);
                }
            }

            Use(paragraph.EndProperties);
        }

        void Use(RunProperties properties)
        {
            properties.Latin = Find(properties.Latin);
            properties.EastAsian = Find(properties.EastAsian);
            properties.ComplexScript = Find(properties.ComplexScript);
        }

        TextFont? Find(TextFont? font)
        {
            return font?.ThemeReference is { } reference && theme.ResolveTypeface(reference, script: null) is { Length: > 0 } typeface ? new TextFont(typeface) : font;
        }
    }

    private static RectangleF GetBounds(TextLayout layout)
    {
        if (layout.Lines.Count == 0)
        {
            return default;
        }

        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        foreach (LayoutLine line in layout.Lines)
        {
            var a = Vector2.Transform(new Vector2(line.Bounds.Left, line.Bounds.Top), layout.FrameTransform);
            var b = Vector2.Transform(new Vector2(line.Bounds.Right, line.Bounds.Bottom), layout.FrameTransform);
            min = Vector2.Min(min, Vector2.Min(a, b));
            max = Vector2.Max(max, Vector2.Max(a, b));
        }

        return RectangleF.FromEdges(min.X, min.Y, max.X, max.Y);
    }
}
