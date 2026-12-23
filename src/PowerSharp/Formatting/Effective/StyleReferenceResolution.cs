// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting
{
    /// <summary>
    /// The entries of the style matrix that the style references of a shape name, with <c>phClr</c> replaced by the color of the reference (FR-FMT-205, FR-FMT-206,
    /// FR-FMT-210). An index past the end of a list gives its last entry and <c>PS1006</c>, and a reference without a color makes <c>phClr</c> black, both as PowerPoint does.
    /// </summary>
    /// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
    internal static class StyleReferenceResolution
    {
        private static readonly ColorSpec s_noColor = ColorSpec.FromSrgb(0, 0, 0);

        /// <summary>Gets the style of the shape, else the nearest one in its placeholder chain.</summary>
        /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
        internal static ShapeStyleReference? Find(Shape shape, PlaceholderChainLinks links)
        {
            var style = ShapeStyleReference.Of(shape);
            for (int i = 0; style is null && i < links.Links.Count; i++)
            {
                style = ShapeStyleReference.Of(links.Links[i]);
            }

            return style;
        }

        internal static Fill? Fill(EffectiveTheme theme, StyleMatrixReference reference)
        {
            int index = theme.IndexInLists(StyleList.Fill, reference.Index);
            return theme.GetFillStyle(index, reference.Color) is { } fill
                ? PlaceholderColorBinding.Bind(fill, reference.Color ?? s_noColor)
                : null;
        }

        internal static LineProperties? Line(EffectiveTheme theme, StyleMatrixReference reference)
        {
            int index = theme.IndexInLists(StyleList.Line, reference.Index);
            return theme.GetLineStyle(index, reference.Color) is { } line
                ? PlaceholderColorBinding.Bind(line, reference.Color ?? s_noColor)
                : null;
        }

        internal static EffectStyle? Effect(EffectiveTheme theme, StyleMatrixReference reference)
        {
            int index = theme.IndexInLists(StyleList.Effect, reference.Index);
            return theme.GetEffectStyle(index, reference.Color) is { } effect
                ? PlaceholderColorBinding.Bind(effect, reference.Color ?? s_noColor)
                : null;
        }
    }
}
namespace PowerSharp.Themes
{
    /// <content>The bounds of the style lists for the formatting chain.</content>
    public sealed partial class EffectiveTheme
    {
        internal int BackgroundFillStyleCount => _formats.BackgroundFillStyles.Count;

        // The index that a reference of a shape means: itself inside its list, the last entry of the list past its end, which is reported.
        // 0 and, for fills, 1000 mean no style, as does any index of an empty list.
        internal int IndexInLists(StyleList list, int index)
        {
            if (index <= 0 || (list == StyleList.Fill && index == NoFillIndex))
            {
                return Math.Max(index, 0);
            }

            int first = list == StyleList.Fill && index > NoFillIndex ? NoFillIndex : 0;
            int count = list switch
            {
                StyleList.Fill => first == 0 ? _formats.FillStyles.Count : _formats.BackgroundFillStyles.Count,
                StyleList.Line => _formats.LineStyles.Count,
                _ => _formats.EffectStyles.Count,
            };
            if (index - first <= count)
            {
                return index;
            }

            Reporter?.Report(
                DiagnosticDescriptors.StyleReferenceIndexOutsideThemeS,
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS1006 {list} {index}"));
            return count == 0 ? 0 : first + count;
        }
    }
    internal enum StyleList
    {
        Fill,
        Line,
        Effect,
    }
}
