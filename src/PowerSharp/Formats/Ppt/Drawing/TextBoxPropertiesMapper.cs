// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Maps the Text properties to the properties of the text frame through table 5.5 of spec chapter 22 (FR-PPT-145, SR-PPT-050, T22.09.06).</summary>
internal static class TextBoxPropertiesMapper
{
    private const int DefaultSideInset = 91440;
    private const int DefaultTopInset = 45720;

    /// <summary>Sets the properties of a text frame.</summary>
    /// <param name="properties">The property tables of the shape.</param>
    /// <param name="isPlaceholder">Whether what is not stated comes from a placeholder; it then declares default values that the table states.</param>
    /// <param name="target">The text frame.</param>
    internal static void Apply(OfficeArtProperties properties, bool isPlaceholder, TextBodyProperties target)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(target);

        // The application computes the margins itself when fAutoTextMargin is set, and the stated ones do not count.
        if (properties.GetBoolean(PropertyIds.TextBooleans, 3) != true)
        {
            target.LoadInsets(
                Inset(properties, PropertyIds.TextLeft, DefaultSideInset, isPlaceholder),
                Inset(properties, PropertyIds.TextTop, DefaultTopInset, isPlaceholder),
                Inset(properties, PropertyIds.TextRight, DefaultSideInset, isPlaceholder),
                Inset(properties, PropertyIds.TextBottom, DefaultTopInset, isPlaceholder));
        }

        if (properties.TryGet(PropertyIds.WrapText, out uint wrap))
        {
            target.Wrap = wrap == 2 ? TextWrapping.None : TextWrapping.Square;
        }

        if (properties.TryGet(PropertyIds.AnchorText, out uint anchor))
        {
            (target.Anchor, target.AnchorCenter) = anchor switch
            {
                1 => (TextAnchor.Center, false),
                2 or 7 => (TextAnchor.Bottom, false),
                3 or 8 => (TextAnchor.Top, true),
                4 => (TextAnchor.Center, true),
                5 or 9 => (TextAnchor.Bottom, true),
                _ => (TextAnchor.Top, false),
            };
        }

        if (properties.TryGet(PropertyIds.TextFlow, out uint flow))
        {
            target.VerticalType = flow switch
            {
                1 => VerticalTextKind.Vertical,
                2 => VerticalTextKind.Vertical270,
                3 => VerticalTextKind.EastAsianVertical,
                5 => VerticalTextKind.WordArtVertical,
                _ => VerticalTextKind.Horizontal,
            };
        }

        if (properties.TryGet(PropertyIds.FontDirection, out uint direction) && direction <= 3)
        {
            target.Rotation = new Angle((int)direction * Angle.Quarter.Units);
        }

        switch (properties.GetBoolean(PropertyIds.TextBooleans, 1))
        {
            case true:
                target.Autofit = new Autofit.Shape();
                break;
            case false when isPlaceholder:
                target.Autofit = new Autofit.None();
                break;
            default:
                break;
        }
    }

    private static Length? Inset(OfficeArtProperties properties, ushort property, int standard, bool isPlaceholder)
    {
        return properties.TryGet(property, out uint value) && (isPlaceholder || (int)value != standard) ? new Length((int)value) : null;
    }
}
