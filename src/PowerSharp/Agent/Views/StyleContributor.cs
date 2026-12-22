// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <see cref="DetailLevel.Style"/> fields of the core model (spec 38 section 5.1, FR-AIX-010): effective values, registered after the Layout contributors.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// Shape: <c>fill</c> and <c>line</c> of an auto shape or connector: the declared value of the shape or of the placeholders it inherits from, else the one its shape style
/// names in the theme; left out when nothing declares one. A line adds <c>width</c> in points.
/// </description></item>
/// <item><description>
/// Paragraph: <c>align</c>; <c>bullet</c> {<c>type</c>, <c>label</c>, <c>font</c>, <c>color</c>} when a bullet is shown; <c>runs</c> [{<c>range</c>, <c>font</c>,
/// <c>eastAsianFont</c>, <c>complexScriptFont</c>, <c>size</c> in points, <c>bold</c>, <c>italic</c>, <c>underline</c>, <c>color</c> or <c>fill</c>}] for its runs and
/// fields, adjacent items with equal formatting merged. The East Asian and complex-script faces are written only for items with such text.
/// </description></item>
/// </list>
/// <para>A color is {<c>theme</c>, the scheme name when it is one; <c>hex</c>, the color shown; <c>alpha</c> in percent when not opaque}. A fill is {<c>type</c>, <c>color</c> or <c>stops</c>}.</para>
/// </remarks>
internal static class StyleContributor
{
    // A placeholder inherits from its layout and master; the bound keeps a broken chain from looping.
    private const int MaxInheritance = 3;

    /// <summary>Gets the contributors in registration order: shape, paragraph.</summary>
    internal static IDeckViewContributor[] All { get; } = [new ShapeStyleContributor(), new ParagraphStyleContributor()];

    /// <summary>Returns a color as {theme, hex, alpha}.</summary>
    /// <param name="color">The color.</param>
    /// <param name="theme">The theme of the page.</param>
    /// <returns>The object.</returns>
    internal static DeckViewValue ColorOf(ColorSpec color, EffectiveTheme theme)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(3);
        if (color.Kind == ColorKind.Scheme && color.Scheme != SchemeColor.Unknown)
        {
            members.Add(new("theme", DeckViewValue.FromToken(ColorTokens.GetSchemeToken(color.Scheme))));
        }

        ColorF resolved = theme.Resolve(color);
        members.Add(new("hex", DeckViewValue.FromToken("#" + Hex(resolved.R) + Hex(resolved.G) + Hex(resolved.B))));
        if (resolved.A < 1f)
        {
            members.Add(new("alpha", DeckViewValue.FromNumber(Math.Round(resolved.A * 100.0, 1, MidpointRounding.ToEven))));
        }

        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    /// <summary>Returns the declared or theme-style fill and line of a shape, with the inheritance of placeholders.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="theme">The theme of its page.</param>
    /// <returns>The fill and the line, each <see langword="null"/> when nothing declares one.</returns>
    internal static (Fill? Fill, LineProperties? Line) FormatOf(Shape shape, EffectiveTheme theme)
    {
        Fill? fill = null;
        LineProperties? line = null;
        Shape? current = shape;
        for (int depth = 0; depth <= MaxInheritance && current is not null; depth++)
        {
            ShapeFormat? format = current switch
            {
                AutoShape auto => auto.FormatOrNull,
                Connector connector => connector.FormatOrNull,
                _ => null,
            };
            fill ??= format?.Fill;
            line ??= format?.Line;
            current = current.Placeholder is null ? null : PlaceholderMatcher.Bind(current).Parent;
        }

        if (ShapeStyleReference.Of(shape) is { } style && shape is AutoShape or Connector)
        {
            fill ??= style.Fill.Index > 0 ? theme.GetFillStyle(style.Fill.Index, style.Fill.Color) : null;
            line ??= style.Line.Index > 0 ? theme.GetLineStyle(style.Line.Index, style.Line.Color) : null;
        }

        return (fill, line);
    }

    private static string Hex(float channel)
    {
        return ((int)Math.Round(Math.Clamp(channel, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);
    }

    internal static List<KeyValuePair<string, DeckViewValue>> FillMembers(Fill fill, EffectiveTheme theme)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(3)
        {
            new("type", DeckViewValue.FromToken(fill switch
            {
                NoFill => "none",
                SolidFill => "solid",
                GradientFill => "gradient",
                PatternFill => "pattern",
                PictureFill => "picture",
                GroupFill => "group",
                _ => "unknown",
            })),
        };
        if (fill is SolidFill solid)
        {
            members.Add(new("color", ColorOf(solid.Color, theme)));
        }
        else if (fill is GradientFill gradient)
        {
            var stops = new List<DeckViewValue>(gradient.Stops.Count);
            foreach (GradientStop stop in gradient.Stops)
            {
                stops.Add(DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("position", DeckViewValue.FromNumber(stop.Position.Percent)),
                    new("color", ColorOf(stop.Color, theme)),
                ])));
            }

            members.Add(new("stops", DeckViewValue.FromArray(stops)));
        }

        return members;
    }

    private sealed class ShapeStyleContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_fill = new("fill", DetailLevel.Style);
        private static readonly DeckViewField s_line = new("line", DetailLevel.Style);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_fill, s_line];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (node is not (AutoShape or Connector) || LayoutContributor.PageOf(node) is not { } page)
            {
                return;
            }

            EffectiveTheme theme = page.GetEffectiveTheme();
            (Fill? fill, LineProperties? line) = FormatOf(node, theme);
            if (fill is not null)
            {
                _ = builder.Set(s_fill, DeckViewValue.FromObject(new DeckViewObject(FillMembers(fill, theme))));
            }

            if (line is not null)
            {
                List<KeyValuePair<string, DeckViewValue>> members = line.Fill is { } lineFill ? FillMembers(lineFill, theme) : [];
                if (line.Width is { } width)
                {
                    members.Add(new("width", DeckViewValue.FromNumber(width.ToPoints())));
                }

                _ = builder.Set(s_line, DeckViewValue.FromObject(new DeckViewObject(members)));
            }
        }
    }

    private sealed class ParagraphStyleContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_align = new("align", DetailLevel.Style);
        private static readonly DeckViewField s_bullet = new("bullet", DetailLevel.Style, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_runs = new("runs", DetailLevel.Style, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_align, s_bullet, s_runs];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            if (LayoutContributor.PageOf(node) is not { } page)
            {
                return;
            }

            EffectiveTheme theme = page.GetEffectiveTheme();
            EffectiveParagraphProperties paragraph = node.GetEffective();
            _ = builder.Set(s_align, DeckViewValue.FromToken(paragraph.Alignment switch
            {
                TextAlignment.Left => "left",
                TextAlignment.Center => "center",
                TextAlignment.Right => "right",
                TextAlignment.Justify => "justify",
                TextAlignment.JustifyLow => "justifyLow",
                TextAlignment.Distributed => "distributed",
                TextAlignment.ThaiDistributed => "thaiDistributed",
                _ => "unknown",
            }));

            EffectiveBullet bullet = node.GetEffectiveBullet();
            if (bullet.IsVisible)
            {
                _ = builder.Set(s_bullet, BulletOf(bullet, theme));
            }

            var runs = new List<DeckViewValue>();
            List<KeyValuePair<string, DeckViewValue>>? open = null;
            DeckViewValue? openFormat = null;
            int start = 0;
            int offset = 0;
            foreach (InlineItem item in node.Items)
            {
                int length = item.AgentLength;
                (string Text, EffectiveRunProperties Properties)? part = item switch
                {
                    Run run => (run.Text, run.GetEffective()),
                    TextField field => (field.CachedText, field.GetEffective()),
                    _ => null,
                };
                if (part is not { } known || length == 0)
                {
                    // Breaks and math end a run of equal formatting only when they take agent text.
                    if (length > 0)
                    {
                        Close(runs, ref open, start, offset);
                    }

                    offset += length;
                    continue;
                }

                List<KeyValuePair<string, DeckViewValue>> members = RunMembers(known.Text, known.Properties, theme);
                var format = DeckViewValue.FromObject(new DeckViewObject(members));
                if (open is null || !format.Equals(openFormat))
                {
                    Close(runs, ref open, start, offset);
                    open = members;
                    openFormat = format;
                    start = offset;
                }

                offset += length;
            }

            Close(runs, ref open, start, offset);
            if (runs.Count > 0)
            {
                _ = builder.Set(s_runs, DeckViewValue.FromArray(runs));
            }
        }

        private static void Close(List<DeckViewValue> runs, ref List<KeyValuePair<string, DeckViewValue>>? open, int start, int end)
        {
            if (open is null)
            {
                return;
            }

            open.Insert(0, new("range", ContentContributor.Range(start, end)));
            runs.Add(DeckViewValue.FromObject(new DeckViewObject(open)));
            open = null;
        }

        private static List<KeyValuePair<string, DeckViewValue>> RunMembers(string text, EffectiveRunProperties run, EffectiveTheme theme)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(10) { new("font", DeckViewValue.FromText(run.Latin.Typeface)) };
            var slots = new Primitives.Unicode.FontSlot[text.Length];
            Primitives.Unicode.CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
            if (Array.IndexOf(slots, Primitives.Unicode.FontSlot.EastAsian) >= 0)
            {
                members.Add(new("eastAsianFont", DeckViewValue.FromText(run.EastAsian.Typeface)));
            }

            if (Array.IndexOf(slots, Primitives.Unicode.FontSlot.ComplexScript) >= 0)
            {
                members.Add(new("complexScriptFont", DeckViewValue.FromText(run.ComplexScript.Typeface)));
            }

            members.Add(new("size", DeckViewValue.FromNumber(run.Size.ToPoints())));
            members.Add(new("bold", DeckViewValue.FromBoolean(run.Bold)));
            members.Add(new("italic", DeckViewValue.FromBoolean(run.Italic)));
            members.Add(new("underline", DeckViewValue.FromBoolean(run.Underline != TextUnderline.None)));
            if (run.Fill is SolidFill solid)
            {
                members.Add(new("color", ColorOf(solid.Color, theme)));
            }
            else
            {
                members.Add(new("fill", DeckViewValue.FromObject(new DeckViewObject(FillMembers(run.Fill, theme)))));
            }

            return members;
        }

        private static DeckViewValue BulletOf(EffectiveBullet bullet, EffectiveTheme theme)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(4)
            {
                new("type", DeckViewValue.FromToken(bullet.Kind switch
                {
                    BulletKind.Character => "character",
                    BulletKind.AutoNumber => "number",
                    BulletKind.Picture => "picture",
                    _ => "unknown",
                })),
            };
            string? label = bullet.Kind == BulletKind.Character ? bullet.Character : bullet.Label;
            if (!string.IsNullOrEmpty(label))
            {
                members.Add(new("label", DeckViewValue.FromText(label)));
            }

            if (bullet.Font is { Typeface.Length: > 0 } font)
            {
                members.Add(new("font", DeckViewValue.FromText(font.Typeface)));
            }

            if (bullet.Color is { } color)
            {
                members.Add(new("color", ColorOf(color, theme)));
            }

            return DeckViewValue.FromObject(new DeckViewObject(members));
        }
    }
}
