// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// The names of the enumeration values in the PSDL text format (docs/formats/psdl-text.md principle 5): the C# member name, never a number.
/// The tables are written out so that the text does not depend on the runtime's enumeration formatting and stays trim and NativeAOT safe;
/// a test compares every table with <c>Enum.GetNames</c>.
/// </summary>
internal static class PsdlNames
{
    private static readonly string[] s_pageKinds = ["Slide", "NotesPage", "HandoutPage", "ShapeThumbnail", "Other"];
    private static readonly string[] s_fillRules = ["NonZero", "EvenOdd"];
    private static readonly string[] s_strokeCaps = ["Flat", "Square", "Round"];
    private static readonly string[] s_strokeJoins = ["Miter", "Round", "Bevel"];
    private static readonly string[] s_extendModes = ["Pad", "Repeat", "Reflect"];
    private static readonly string[] s_gradientSpaces = ["Srgb", "LinearSrgb"];
    private static readonly string[] s_alphaInterpolations = ["Premultiplied", "Straight"];
    private static readonly string[] s_imageTileModes = ["None", "Tile", "FlipX", "FlipY", "FlipXY"];
    private static readonly string[] s_alignments = ["TopLeft", "Top", "TopRight", "Left", "Center", "Right", "BottomLeft", "Bottom", "BottomRight"];
    private static readonly string[] s_imageInterpolations = ["Bilinear", "Nearest", "Bicubic", "HighQuality"];
    private static readonly string[] s_imageFormats = ["Png", "Jpeg", "Gif", "Bmp", "Tiff", "WebP", "Emf", "Wmf", "Svg", "Other"];
    private static readonly string[] s_imageColorSpaces = ["Srgb", "Gray", "Cmyk", "Lab", "ProfiledRgb"];
    private static readonly string[] s_blendModes =
    [
        "Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn", "HardLight", "SoftLight", "Difference",
        "Exclusion", "Hue", "Saturation", "Color", "Luminosity",
    ];

    private static readonly string[] s_compositeOperators =
    [
        "SourceOver", "Clear", "Copy", "Destination", "DestinationOver", "SourceIn", "DestinationIn", "SourceOut", "DestinationOut", "SourceAtop",
        "DestinationAtop", "Xor", "PlusLighter",
    ];

    private static readonly string[] s_artifactKinds = ["Background", "Pagination", "Layout"];
    private static readonly string[] s_structureRoles =
    [
        "Document", "Part", "Sect", "H1", "H2", "H3", "H4", "H5", "H6", "P", "Span", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD",
        "Figure", "Caption", "Formula", "Note", "Link", "Annot",
    ];

    private static readonly string[] s_namedActions = ["NextPage", "PreviousPage", "FirstPage", "LastPage", "EndShow"];
    private static readonly string[] s_tableHeaderScopes = ["Row", "Column", "Both"];
    private static readonly string[] s_listNumberings =
    [
        "None", "Disc", "Circle", "Square", "Decimal", "UpperRoman", "LowerRoman", "UpperAlpha", "LowerAlpha",
    ];

    private static readonly string[] s_glyphOrientations = ["Horizontal", "Vertical"];
    private static readonly string[] s_fontFaceStyles = ["Normal", "Italic", "Oblique"];

    // Stretch values start at 1.
    private static readonly string[] s_fontFaceStretches =
    [
        "UltraCondensed", "ExtraCondensed", "Condensed", "SemiCondensed", "Normal", "SemiExpanded", "Expanded", "ExtraExpanded", "UltraExpanded",
    ];

    internal static string Of(PageKind value)
    {
        return Pick(s_pageKinds, (int)value, 0, nameof(PageKind));
    }

    internal static string Of(FillRule value)
    {
        return Pick(s_fillRules, (int)value, 0, nameof(FillRule));
    }

    internal static string Of(StrokeCap value)
    {
        return Pick(s_strokeCaps, (int)value, 0, nameof(StrokeCap));
    }

    internal static string Of(StrokeJoin value)
    {
        return Pick(s_strokeJoins, (int)value, 0, nameof(StrokeJoin));
    }

    internal static string Of(ExtendMode value)
    {
        return Pick(s_extendModes, (int)value, 0, nameof(ExtendMode));
    }

    internal static string Of(GradientSpace value)
    {
        return Pick(s_gradientSpaces, (int)value, 0, nameof(GradientSpace));
    }

    internal static string Of(AlphaInterpolation value)
    {
        return Pick(s_alphaInterpolations, (int)value, 0, nameof(AlphaInterpolation));
    }

    internal static string Of(ImageTileMode value)
    {
        return Pick(s_imageTileModes, (int)value, 0, nameof(ImageTileMode));
    }

    internal static string Of(ImageAlignment value)
    {
        return Pick(s_alignments, (int)value, 0, nameof(ImageAlignment));
    }

    internal static string Of(EffectAlignment value)
    {
        return Pick(s_alignments, (int)value, 0, nameof(EffectAlignment));
    }

    internal static string Of(ImageInterpolation value)
    {
        return Pick(s_imageInterpolations, (int)value, 0, nameof(ImageInterpolation));
    }

    internal static string Of(ImageFormat value)
    {
        return Pick(s_imageFormats, (int)value, 0, nameof(ImageFormat));
    }

    internal static string Of(ImageColorSpace value)
    {
        return Pick(s_imageColorSpaces, (int)value, 0, nameof(ImageColorSpace));
    }

    internal static string Of(BlendMode value)
    {
        return Pick(s_blendModes, (int)value, 0, nameof(BlendMode));
    }

    internal static string Of(CompositeOperator value)
    {
        return Pick(s_compositeOperators, (int)value, 0, nameof(CompositeOperator));
    }

    internal static string Of(ArtifactKind value)
    {
        return Pick(s_artifactKinds, (int)value, 0, nameof(ArtifactKind));
    }

    internal static string Of(StructureRole value)
    {
        return Pick(s_structureRoles, (int)value, 0, nameof(StructureRole));
    }

    internal static string Of(NamedAction value)
    {
        return Pick(s_namedActions, (int)value, 0, nameof(NamedAction));
    }

    internal static string Of(TableHeaderScope value)
    {
        return Pick(s_tableHeaderScopes, (int)value, 0, nameof(TableHeaderScope));
    }

    internal static string Of(ListNumbering value)
    {
        return Pick(s_listNumberings, (int)value, 0, nameof(ListNumbering));
    }

    internal static string Of(GlyphOrientation value)
    {
        return Pick(s_glyphOrientations, (int)value, 0, nameof(GlyphOrientation));
    }

    internal static string Of(FontFaceStyle value)
    {
        return Pick(s_fontFaceStyles, (int)value, 0, nameof(FontFaceStyle));
    }

    internal static string Of(FontFaceStretch value)
    {
        return Pick(s_fontFaceStretches, (int)value, 1, nameof(FontFaceStretch));
    }

    private static string Pick(string[] names, int value, int first, string type)
    {
        int index = value - first;
        if ((uint)index >= (uint)names.Length)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The value {value} is not a defined {type}, so the text form has no name for it."));
        }

        return names[index];
    }
}
