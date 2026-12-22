// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Themes;

/// <summary>The style of a shape (<c>p:style</c>): references into the style matrix and the fonts of the theme (spec 08 section 3.3, FR-THM-140).</summary>
/// <remarks>
/// A style has one owner, the shape that it is set on. A new style refers to nothing: all indexes are 0 and the font collection is
/// <see cref="ThemeFontCollectionIndex.None"/>, with no colors.
/// </remarks>
public sealed class ShapeStyleReference : ModelNode
{
    private StyleMatrixReference _line;
    private StyleMatrixReference _fill;
    private StyleMatrixReference _effect;
    private FontReference _font;

    /// <summary>Gets or sets the line style (<c>a:lnRef</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixReference Line
    {
        get => _line;
        set => SetMatrix(ref _line, value, StyleReferenceParts.Line);
    }

    /// <summary>Gets or sets the fill style (<c>a:fillRef</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixReference Fill
    {
        get => _fill;
        set => SetMatrix(ref _fill, value, StyleReferenceParts.Fill);
    }

    /// <summary>Gets or sets the effect style (<c>a:effectRef</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixReference Effect
    {
        get => _effect;
        set => SetMatrix(ref _effect, value, StyleReferenceParts.Effect);
    }

    /// <summary>Gets or sets the font reference (<c>a:fontRef</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The collection is not a member of <see cref="ThemeFontCollectionIndex"/>.</exception>
    public FontReference Font
    {
        get => _font;
        set
        {
            ModelProperty.ThrowIfUndefined(value.Collection, nameof(value));
            if (value.Collection != _font.Collection)
            {
                UnknownCollection = null;
            }

            Absent &= ~StyleReferenceParts.Font;
            _ = ModelProperty.Set(this, ref _font, value);
        }
    }

    // What the file did not declare and nobody has set since: the writer leaves it out again.
    internal StyleReferenceParts Absent { get; set; }

    // The a:fontRef@idx token of a file that is none of the three, written back while the collection is unchanged.
    internal string? UnknownCollection { get; set; }

    internal override string DiagnosticName => "a shape style";

    // The style of a shape of any kind, or null when it has none.
    internal static ShapeStyleReference? Of(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Style,
            Connector connector => connector.Style,
            PictureFrame picture => picture.Style,
            _ => null,
        };
    }

    // A detached copy with the same references and preserved content, for a copy of the shape.
    internal ShapeStyleReference Copy()
    {
        var copy = new ShapeStyleReference
        {
            _line = _line,
            _fill = _fill,
            _effect = _effect,
            _font = _font,
            Absent = Absent,
            UnknownCollection = UnknownCollection,
        };
        ShapeFormat.CopyPreserved(this, copy);
        return copy;
    }

    private void SetMatrix(ref StyleMatrixReference field, StyleMatrixReference value, StyleReferenceParts part)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value.Index, nameof(value));
        Absent &= ~part;
        _ = ModelProperty.Set(this, ref field, value);
    }
}

[Flags]
internal enum StyleReferenceParts
{
    None = 0,
    Line = 1,
    Fill = 2,
    Effect = 4,
    Font = 8,
}
