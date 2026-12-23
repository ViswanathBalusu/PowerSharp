// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formatting
{
    /// <summary>
    /// The entries of the style matrix that the style references of a shape name, with <c>phClr</c> replaced by the color of the reference (FR-FMT-205, FR-FMT-206,
    /// FR-FMT-210). An index outside a list gives no style and <c>PS1006</c>.
    /// </summary>
    internal static class StyleReferenceResolution
    {
        /// <summary>Gets the style of the shape, else the nearest one in its placeholder chain.</summary>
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
            return theme.HasStyle(StyleList.Fill, reference.Index) && theme.GetFillStyle(reference.Index, reference.Color) is { } fill
                ? PlaceholderColorBinding.Bind(fill, reference.Color)
                : null;
        }

        internal static LineProperties? Line(EffectiveTheme theme, StyleMatrixReference reference)
        {
            return theme.HasStyle(StyleList.Line, reference.Index) && theme.GetLineStyle(reference.Index, reference.Color) is { } line
                ? PlaceholderColorBinding.Bind(line, reference.Color)
                : null;
        }

        internal static EffectStyle? Effect(EffectiveTheme theme, StyleMatrixReference reference)
        {
            return theme.HasStyle(StyleList.Effect, reference.Index) && theme.GetEffectStyle(reference.Index, reference.Color) is { } effect
                ? PlaceholderColorBinding.Bind(effect, reference.Color)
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

        // Whether the index names an entry. 0 and, for fills, 1000 mean no style; any other index outside a list is reported.
        internal bool HasStyle(StyleList list, int index)
        {
            if (index <= 0 || (list == StyleList.Fill && index == NoFillIndex))
            {
                return false;
            }

            bool exists = list switch
            {
                StyleList.Fill => index > NoFillIndex ? index - NoFillIndex <= _formats.BackgroundFillStyles.Count : index <= _formats.FillStyles.Count,
                StyleList.Line => index <= _formats.LineStyles.Count,
                _ => index <= _formats.EffectStyles.Count,
            };
            if (!exists)
            {
                Reporter?.Report(
                    DiagnosticDescriptors.StyleReferenceIndexOutsideThemeS,
                    deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS1006 {list} {index}"));
            }

            return exists;
        }
    }

    internal enum StyleList
    {
        Fill,
        Line,
        Effect,
    }
}
