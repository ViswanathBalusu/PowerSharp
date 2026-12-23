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
/// <item><description>Paragraph: see <see cref="TextStyleViewBuilder"/>.</description></item>
/// </list>
/// <para>A color is {<c>theme</c>, the scheme name when it is one; <c>hex</c>, the color shown; <c>alpha</c> in percent when not opaque}. A fill is {<c>type</c>, <c>color</c> or <c>stops</c>}.</para>
/// </remarks>
internal static class StyleContributor
{
    // A placeholder inherits from its layout and master; the bound keeps a broken chain from looping.
    private const int MaxInheritance = 3;

    /// <summary>Gets the contributors in registration order: shape, paragraph.</summary>
    internal static IDeckViewContributor[] All { get; } = [new ShapeStyleContributor(), TextStyleViewBuilder.Style];

    /// <summary>Returns a color as {theme, hex, alpha}.</summary>
    /// <param name="color">The color.</param>
    /// <param name="theme">The theme of the page.</param>
    /// <returns>The object.</returns>
    internal static DeckViewValue ColorOf(ColorSpec color, EffectiveTheme theme)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(3);

        // phClr stands for the color of whoever uses a style; where nothing gives one it is the text color, and it is never named.
        if (color.Kind == ColorKind.Scheme && color.Scheme == SchemeColor.PlaceholderColor)
        {
            color = PlaceholderColorBinding.Bind(color, ColorSpec.FromScheme(SchemeColor.Text1));
        }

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
            // The style of the theme with the color of the reference in place of phClr, as the effective format has it.
            fill ??= StyleReferenceResolution.Fill(theme, style.Fill);
            line ??= StyleReferenceResolution.Line(theme, style.Line);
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
}
