// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.RichText;

/// <summary>
/// What the font reference of the style of a shape (<c>p:style/a:fontRef</c>) gives the text of the shape (spec 11 section 6.1.1 level 7, FR-TXT-136): the three theme typefaces of its
/// collection and its color. With <c>idx="none"</c> only the color counts, as in PowerPoint.
/// </summary>
internal sealed class ShapeStyleTextLevel
{
    internal ShapeStyleTextLevel(ShapeFontDefaults defaults, ModelNode? node)
    {
        Latin = ToFont(defaults.Latin);
        EastAsian = ToFont(defaults.EastAsian);
        ComplexScript = ToFont(defaults.ComplexScript);
        Fill = defaults.Color is { } color ? new SolidFill(color) : null;
        Node = node;
    }

    internal TextFont? Latin { get; }

    internal TextFont? EastAsian { get; }

    internal TextFont? ComplexScript { get; }

    internal Fill? Fill { get; }

    internal ModelNode? Node { get; }

    /// <summary>Gets the level of a shape, or <see langword="null"/> when it has no style.</summary>
    internal static ShapeStyleTextLevel? Of(Shape shape)
    {
        return EffectiveTheme.GetFontDefaults(shape) is { } defaults ? new ShapeStyleTextLevel(defaults, ShapeStyleReference.Of(shape)) : null;
    }

    private static TextFont? ToFont(ThemeFontRef? reference)
    {
        return reference is { } known ? TextFont.FromTheme(known) : null;
    }
}
