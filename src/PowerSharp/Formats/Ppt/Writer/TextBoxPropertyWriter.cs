// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Turns the properties of a text body into those of a text box: the inverse of <see cref="TextBoxPropertiesMapper"/> (FR-PPT-323).</summary>
internal static class TextBoxPropertyWriter
{
    private const int SideInset = 91440;
    private const int TopInset = 45720;

    /// <summary>Writes the properties that differ from what the shape has without them, and those that the body declares.</summary>
    /// <param name="target">The properties of the shape.</param>
    /// <param name="body">Its text.</param>
    /// <param name="inherited">The properties of the placeholder that it follows, or <see langword="null"/> when the defaults of the format count.</param>
    internal static void Write(OfficeArtPropertyWriter target, TextBody body, EffectiveTextBodyProperties? inherited)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(body);
        EffectiveTextBodyProperties own = body.GetEffective();

        // A value that a placeholder declares stays its own, also when the master has the same one now.
        TextBodyProperties? declared = inherited is null ? null : body.Properties;
        Set(PropertyIds.TextLeft, ToInset(own.InsetLeft), inherited is null ? SideInset : ToInset(inherited.InsetLeft), declared?.InsetLeft is not null);
        Set(PropertyIds.TextTop, ToInset(own.InsetTop), inherited is null ? TopInset : ToInset(inherited.InsetTop), declared?.InsetTop is not null);
        Set(PropertyIds.TextRight, ToInset(own.InsetRight), inherited is null ? SideInset : ToInset(inherited.InsetRight), declared?.InsetRight is not null);
        Set(PropertyIds.TextBottom, ToInset(own.InsetBottom), inherited is null ? TopInset : ToInset(inherited.InsetBottom), declared?.InsetBottom is not null);
        Set(PropertyIds.WrapText, ToWrap(own), inherited is null ? 0 : ToWrap(inherited), declared?.Wrap is not null);
        Set(PropertyIds.AnchorText, ToAnchor(own.Anchor, own.AnchorCenter), inherited is null ? 0 : ToAnchor(inherited.Anchor, inherited.AnchorCenter), declared?.Anchor is not null || declared?.AnchorCenter is not null);
        Set(PropertyIds.TextFlow, ToFlow(own.VerticalType), inherited is null ? 0 : ToFlow(inherited.VerticalType), declared?.VerticalType is not null);
        Set(PropertyIds.FontDirection, ToDirection(own), inherited is null ? 0 : ToDirection(inherited), false);
        bool fits = own.Autofit is Autofit.Shape;
        if (inherited is null || declared?.Autofit is not null || fits != inherited.Autofit is Autofit.Shape)
        {
            // Bit 2 would fit the text to the shape, which PowerPoint always turns off (measured).
            target.SetBoolean(PropertyIds.TextBooleans, 1, fits);
            target.SetBoolean(PropertyIds.TextBooleans, 2, false);
        }

        void Set(ushort id, int value, int without, bool isDeclared)
        {
            if (isDeclared)
            {
                target.Set(id, value);
            }
            else
            {
                target.Set(id, value, without);
            }
        }
    }

    /// <summary>Writes the text box of a table cell.</summary>
    /// <param name="target">The properties of the shape of the cell.</param>
    /// <param name="cell">The format of the cell that is in effect.</param>
    internal static void Write(OfficeArtPropertyWriter target, EffectiveCellFormat cell)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(cell);
        target.Set(PropertyIds.TextLeft, ToInset(cell.MarginLeft.Value), SideInset);
        target.Set(PropertyIds.TextTop, ToInset(cell.MarginTop.Value), TopInset);
        target.Set(PropertyIds.TextRight, ToInset(cell.MarginRight.Value), SideInset);
        target.Set(PropertyIds.TextBottom, ToInset(cell.MarginBottom.Value), TopInset);
        target.Set(PropertyIds.AnchorText, ToAnchor(cell.Anchor.Value, cell.AnchorCenter.Value), 0);
        target.Set(PropertyIds.TextFlow, ToFlow(cell.Vertical.Value), 0);
        target.SetBoolean(PropertyIds.TextBooleans, 1, false);
        target.SetBoolean(PropertyIds.TextBooleans, 2, false);
    }

    private static int ToInset(Length value)
    {
        return (int)Math.Clamp(value.Emu, int.MinValue, int.MaxValue);
    }

    private static int ToWrap(EffectiveTextBodyProperties value)
    {
        return value.Wrap == TextWrapping.None ? 2 : 0;
    }

    private static int ToAnchor(TextAnchor anchor, bool isCentered)
    {
        int place = anchor switch
        {
            TextAnchor.Center => 1,
            TextAnchor.Bottom => 2,
            _ => 0,
        };
        return place + (isCentered ? 3 : 0);
    }

    private static int ToFlow(VerticalTextKind value)
    {
        return value switch
        {
            VerticalTextKind.Vertical => 1,
            VerticalTextKind.Vertical270 => 2,
            VerticalTextKind.EastAsianVertical or VerticalTextKind.MongolianVertical => 3,
            VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl => 5,
            _ => 0,
        };
    }

    // The format turns text by quarters only.
    private static int ToDirection(EffectiveTextBodyProperties value)
    {
        int units = value.Rotation.Normalize().Units;
        return units % Angle.Quarter.Units == 0 ? units / Angle.Quarter.Units : 0;
    }
}
