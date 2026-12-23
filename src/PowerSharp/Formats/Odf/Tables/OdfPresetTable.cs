// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>One row of table 5.4 of spec chapter 23.</summary>
/// <param name="Name">The value of <c>draw:type</c>.</param>
/// <param name="ShapeType">The value of <c>MSOSPT</c> with the same modifiers, or 0 for a preset without any in the binary format.</param>
/// <param name="IsExact">Whether the preset with converted modifiers draws the path that LibreOffice writes; otherwise the path is used (FR-ODP-141).</param>
internal readonly record struct OdfPresetRow(string Name, ushort ShapeType, bool IsExact)
{
    /// <summary>Gets the preset for a row without a shape type.</summary>
    public PresetShape? OwnPreset { get; init; }

    /// <summary>Gets the preset, or <see langword="null"/> for a text warp.</summary>
    public PresetShape? Preset => OwnPreset ?? (Warp is null ? MsosptMap.Get(ShapeType).Preset : null);

    /// <summary>Gets the text warp, or <see langword="null"/>.</summary>
    public TextWarpPreset? Warp => OwnPreset is null ? MsosptMap.Get(ShapeType).Warp : null;
}

/// <summary>The names that LibreOffice gives to custom shapes and fontwork, with their counterparts in the model (spec 23 table 5.4, SR-ODP-020, T23.06.01).</summary>
/// <remarks>
/// ODF does not standardize the names. The table was made by comparing the paths that LibreOffice 26.8 writes with the presets, at three sizes and with two sets
/// of modifiers; docs/research/odf-presets.md has the numbers. The modifiers count like the adjust values of the binary format, so
/// <see cref="AdjustValueMap"/> converts them; only its angles are 16.16 degrees where ODF has whole ones.
/// </remarks>
internal static class OdfPresetTable
{
    private static readonly OdfPresetRow[] s_rows =
    [
        new("rectangle", 1, true),
        new("round-rectangle", 2, true),
        new("ellipse", 3, true),
        new("diamond", 4, true),
        new("isosceles-triangle", 5, true),
        new("right-triangle", 6, true),
        new("parallelogram", 7, true),
        new("trapezoid", 8, false),
        new("hexagon", 9, true),
        new("octagon", 10, true),
        new("cross", 11, true),
        new("star4", 187, true),
        new("star5", 12, true),
        new("star8", 58, true),
        new("star24", 92, true),
        new("right-arrow", 13, true),
        new("left-arrow", 66, true),
        new("up-arrow", 68, true),
        new("down-arrow", 67, true),
        new("left-right-arrow", 69, true),
        new("up-down-arrow", 70, true),
        new("quad-arrow", 76, false),
        new("circular-arrow", 99, false),
        new("notched-right-arrow", 94, true),
        new("striped-right-arrow", 93, false),
        new("pentagon-right", 15, true),
        new("chevron", 55, true),
        new("block-arc", 95, false),
        new("can", 22, true),
        new("cube", 16, true),
        new("paper", 65, false),
        new("smiley", 96, false),
        new("sun", 183, true),
        new("moon", 184, false),
        new("heart", 74, false),
        new("lightning", 73, true),
        new("forbidden", 57, false),
        new("ring", 23, false),
        new("horizontal-scroll", 98, true),
        new("vertical-scroll", 97, true),
        new("bang", 71, false),
        new("left-bracket", 85, true),
        new("right-bracket", 86, true),
        new("left-brace", 87, true),
        new("right-brace", 88, true),
        new("bracket-pair", 185, false),
        new("brace-pair", 186, false),
        new("quad-bevel", 84, true),
        new("flowchart-process", 109, true),
        new("flowchart-alternate-process", 176, true),
        new("flowchart-decision", 110, true),
        new("flowchart-data", 111, true),
        new("flowchart-predefined-process", 112, false),
        new("flowchart-internal-storage", 113, false),
        new("flowchart-document", 114, false),
        new("flowchart-multidocument", 115, false),
        new("flowchart-terminator", 116, true),
        new("flowchart-preparation", 117, true),
        new("flowchart-manual-input", 118, true),
        new("flowchart-manual-operation", 119, true),
        new("flowchart-connector", 120, true),
        new("flowchart-off-page-connector", 177, true),
        new("flowchart-card", 121, true),
        new("flowchart-punched-tape", 122, false),
        new("flowchart-summing-junction", 123, true),
        new("flowchart-or", 124, true),
        new("flowchart-collate", 125, true),
        new("flowchart-sort", 126, true),
        new("flowchart-extract", 127, true),
        new("flowchart-merge", 128, true),
        new("flowchart-stored-data", 130, true),
        new("flowchart-delay", 135, true),
        new("flowchart-sequential-access", 131, false),
        new("flowchart-magnetic-disk", 132, false),
        new("flowchart-direct-access-storage", 133, false),
        new("flowchart-display", 134, true),
        new("rectangular-callout", 61, false),
        new("round-rectangular-callout", 62, false),
        new("round-callout", 63, false),
        new("cloud-callout", 106, false),
        new("line-callout-1", 47, true),
        new("line-callout-2", 48, true),
        new("line-callout-3", 49, false),
        new("left-arrow-callout", 77, true),
        new("right-arrow-callout", 78, true),
        new("up-arrow-callout", 79, true),
        new("down-arrow-callout", 80, true),
        new("left-right-arrow-callout", 81, true),
        new("up-down-arrow-callout", 82, true),
        new("quad-arrow-callout", 83, false),
        new("pentagon", 56, true),
        new("fontwork-plain-text", 136, true),
        new("fontwork-stop", 137, true),
        new("fontwork-triangle-up", 138, true),
        new("fontwork-triangle-down", 139, true),
        new("fontwork-chevron-up", 140, true),
        new("fontwork-chevron-down", 141, true),
        new("fontwork-arch-up-curve", 144, true),
        new("fontwork-arch-down-curve", 145, true),
        new("fontwork-circle-curve", 146, true),
        new("fontwork-open-circle-curve", 147, true),
        new("fontwork-arch-up-pour", 148, true),
        new("fontwork-arch-down-pour", 149, true),
        new("fontwork-circle-pour", 150, true),
        new("fontwork-open-circle-pour", 151, true),
        new("fontwork-curve-up", 152, true),
        new("fontwork-curve-down", 153, true),
        new("fontwork-wave", 156, true),
        new("fontwork-inflate", 160, true),
        new("fontwork-fade-right", 168, true),
        new("fontwork-fade-left", 169, true),
        new("fontwork-fade-up", 170, true),
        new("fontwork-fade-down", 171, true),
        new("fontwork-slant-up", 172, true),
        new("fontwork-slant-down", 173, true),
        new("star6", 0, false) { OwnPreset = PresetShape.Star6 },
        new("star12", 0, false) { OwnPreset = PresetShape.Star12 },
        new("cloud", 0, false) { OwnPreset = PresetShape.Cloud },
        new("frame", 0, false) { OwnPreset = PresetShape.Frame },
    ];

    private static readonly Dictionary<string, OdfPresetRow> s_byName = CreateIndex();

    /// <summary>Gets the rows.</summary>
    public static IReadOnlyList<OdfPresetRow> Rows => s_rows;

    /// <summary>Finds a row.</summary>
    /// <param name="name">The value of <c>draw:type</c>; case is significant.</param>
    /// <param name="row">The row.</param>
    /// <returns>Whether there is one.</returns>
    public static bool TryGet(string name, out OdfPresetRow row)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_byName.TryGetValue(name, out row);
    }

    /// <summary>Converts modifiers to the guides of the preset or warp of a shape type.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="modifiers">The modifiers; a missing one has its default.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>The guides; empty for a shape type without adjust values.</returns>
    public static GeometryGuide[] ConvertModifiers(ushort shapeType, IReadOnlyList<double> modifiers, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        return AdjustValueMap.ToGuides(shapeType, AdjustValueMap.Convert(shapeType, Adjust, width, height));

        int? Adjust(int number)
        {
            if (number > modifiers.Count)
            {
                return null;
            }

            double value = modifiers[number - 1] * (number == 1 && shapeType is >= 144 and <= 151 ? 65536 : 1);
            return (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), -int.MaxValue, int.MaxValue);
        }
    }

    private static Dictionary<string, OdfPresetRow> CreateIndex()
    {
        var index = new Dictionary<string, OdfPresetRow>(s_rows.Length, StringComparer.Ordinal);
        foreach (OdfPresetRow row in s_rows)
        {
            index.Add(row.Name, row);
        }

        return index;
    }
}
