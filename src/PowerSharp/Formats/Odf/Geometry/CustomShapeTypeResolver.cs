// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>What a <c>draw:type</c> means.</summary>
/// <param name="Preset">The preset geometry, or <see langword="null"/> when the path of the element is to be used.</param>
/// <param name="Warp">The text warp of fontwork, or <see langword="null"/>.</param>
/// <param name="IsExact">Whether <paramref name="Preset"/> draws the same as the path; otherwise it is only for an element without a path.</param>
/// <param name="IsKnown">Whether the name is known; <c>non-primitive</c> is, and means the path.</param>
internal readonly record struct CustomShapeResolution(PresetGeometry? Preset, TextWarp? Warp, bool IsExact, bool IsKnown);

/// <summary>
/// Finds what a <c>draw:type</c> stands for (FR-ODP-140, FR-ODP-141), in this order: <c>ooxml-</c> and the token of a preset, whose adjust values are the
/// modifiers; <c>mso-spt</c> and the number of a shape type of the binary format; a name of <see cref="OdfPresetTable"/>.
/// </summary>
internal static class CustomShapeTypeResolver
{
    private const string OoxmlPrefix = "ooxml-";
    private const string BinaryPrefix = "mso-spt";

    /// <summary>Resolves a type.</summary>
    /// <param name="type">The value of <c>draw:type</c>, or <see langword="null"/>.</param>
    /// <param name="modifiers">The modifiers.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>What it stands for.</returns>
    public static CustomShapeResolution Resolve(string? type, IReadOnlyList<double> modifiers, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        if (string.IsNullOrEmpty(type) || type == "non-primitive")
        {
            return new CustomShapeResolution(null, null, false, true);
        }

        if (type.StartsWith(OoxmlPrefix, StringComparison.Ordinal))
        {
            return ResolveOoxml(type.AsSpan(OoxmlPrefix.Length), modifiers);
        }

        if (type.StartsWith(BinaryPrefix, StringComparison.Ordinal))
        {
            return ushort.TryParse(type.AsSpan(BinaryPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out ushort number) && number < MsosptMap.Count
                ? ResolveBinary(number, modifiers, width, height)
                : default;
        }

        if (!OdfPresetTable.TryGet(type, out OdfPresetRow row))
        {
            return default;
        }

        GeometryGuide[] guides = OdfPresetTable.ConvertModifiers(row.ShapeType, modifiers, width.Emu, height.Emu);
        return row.Warp is { } warp
            ? new CustomShapeResolution(null, new TextWarp(warp, guides), true, true)
            : new CustomShapeResolution(new PresetGeometry(row.Preset!.Value, guides), null, row.IsExact, true);
    }

    private static CustomShapeResolution ResolveOoxml(ReadOnlySpan<char> token, IReadOnlyList<double> modifiers)
    {
        if (PresetShapeTokens.TryParse(token, out PresetShape preset))
        {
            var geometry = PresetGeometry.Create(preset);
            IReadOnlyList<AdjustmentInfo> adjustments = geometry.DescribeAdjustments();
            var guides = new List<GeometryGuide>();
            for (int i = 0; i < adjustments.Count && i < modifiers.Count; i++)
            {
                double value = Math.Clamp(Math.Round(modifiers[i], MidpointRounding.AwayFromZero), -GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude);
                guides.Add(new GeometryGuide(adjustments[i].Name, new GuideFormula(GuideOperator.Value, GeometryValue.Of((long)value))));
            }

            return new CustomShapeResolution(new PresetGeometry(preset, guides), null, true, true);
        }

        // Geometry of its own that came from an OOXML file.
        return token is "non-primitive" ? new CustomShapeResolution(null, null, false, true) : default;
    }

    private static CustomShapeResolution ResolveBinary(ushort number, IReadOnlyList<double> modifiers, Length width, Length height)
    {
        MsosptEntry entry = MsosptMap.Get(number);
        if (entry.Kind == MsosptKind.Custom)
        {
            return new CustomShapeResolution(null, null, false, true);
        }

        GeometryGuide[] guides = OdfPresetTable.ConvertModifiers(number, modifiers, width.Emu, height.Emu);
        return entry.Warp is { } warp
            ? new CustomShapeResolution(null, new TextWarp(warp, guides), true, true)
            : new CustomShapeResolution(new PresetGeometry(entry.Preset ?? PresetShape.Rectangle, guides), null, entry.Kind is not (MsosptKind.Legacy or MsosptKind.WordArt) && entry.IsExact, true);
    }
}
