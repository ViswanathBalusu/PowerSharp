// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Translates the attribute values whose syntax differs between the conformance classes (spec 04, spec 21 section 6.9, FR-PPTX-183, FR-PPTX-185): percentages, on/off values, lengths with a
/// unit, and the vocabulary that <c>a:graphicData@uri</c> names.
/// </summary>
/// <remarks>
/// <para>
/// <b>The table.</b> The rows are the attributes whose simple type differs between the schemas of ISO/IEC 29500-1 (Strict) and ISO/IEC 29500-4 (Transitional): the Strict type is a percent string
/// where the Transitional union also allows an integer, and Strict takes no <c>on</c> or <c>off</c>. The names are compared by element and attribute because the schemas give no element name two
/// such types.
/// </para>
/// <para>
/// <b>Units.</b> DrawingML and PresentationML count 1/1,000 percent, charts count whole percent. The integers of <c>dgm:prSet</c> are read as 1/1,000 percent.
/// </para>
/// <para><b>Other text.</b> A value that is not of the form that has to change, such as <c>indefinite</c> or the name of a guide, stays as it is.</para>
/// </remarks>
internal static class ConformanceValues
{
    private const string DrawingMl = OoxmlNamespaces.DrawingMlTransitional;
    private const string PresentationMl = OoxmlNamespaces.PresentationMlTransitional;
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Diagram = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string Math = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const int EmuPerHundredthPoint = 127;

    private static readonly FrozenDictionary<(string NamespaceUri, string Element, string Attribute), ValueKind> s_table = BuildTable();

    private enum ValueKind
    {
        // An integer of 1/1,000 percent.
        Percentage,

        // An integer of whole percent.
        WholePercentage,

        OnOff,

        // A length in EMU.
        Length,

        // A length in 1/100 point.
        TextLength,

        GraphicDataUri,
    }

    /// <summary>Translates the value of an attribute that is in no namespace.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="attribute">The name of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <param name="target">The conformance class that is written.</param>
    /// <returns>The value in the syntax of the class, or <paramref name="value"/> itself when it needs no change.</returns>
    public static string Translate(string namespaceUri, string element, string attribute, string value, OoxmlConformance target)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!s_table.TryGetValue((namespaceUri, element, attribute), out ValueKind kind))
        {
            return value;
        }

        bool isStrict = target == OoxmlConformance.Strict;
        return kind switch
        {
            ValueKind.Percentage => isStrict ? ToPercentString(value, 1000) : ToInteger(value, 1000),
            ValueKind.WholePercentage => isStrict ? ToPercentString(value, 1) : ToInteger(value, 1),
            ValueKind.OnOff => isStrict ? ToBoolean(value) : value,
            ValueKind.GraphicDataUri => isStrict ? GraphicDataUriTable.ToStrictUri(value) : GraphicDataUriTable.ToTransitionalUri(value),

            // Every class but the first edition takes a length with a unit.
            _ => target == OoxmlConformance.Ecma376First ? ToUnqualified(value, kind == ValueKind.TextLength ? EmuPerHundredthPoint : 1) : value,
        };
    }

    private static string ToPercentString(string value, int unitsPerPercent)
    {
        if (!int.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int units))
        {
            return value;
        }

        // The quotient is exact and has at most three decimals.
        return ((decimal)units / unitsPerPercent).ToString("0.###", CultureInfo.InvariantCulture) + "%";
    }

    private static string ToInteger(string value, int unitsPerPercent)
    {
        ReadOnlySpan<char> text = value.AsSpan().Trim();
        if (!text.EndsWith("%", StringComparison.Ordinal)
            || !decimal.TryParse(text[..^1], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal percent)
            || decimal.Abs(percent) > int.MaxValue / unitsPerPercent)
        {
            return value;
        }

        return ((int)decimal.Round(percent * unitsPerPercent, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
    }

    private static string ToBoolean(string value)
    {
        return value.AsSpan().Trim() switch
        {
            "on" => "1",
            "off" => "0",
            _ => value,
        };
    }

    private static string ToUnqualified(string value, int emuPerUnit)
    {
        ReadOnlySpan<char> text = value.AsSpan().Trim();
        if (text.Length < 3 || !char.IsAsciiLetter(text[^1]) || !(char.IsAsciiDigit(text[0]) || text[0] is '-' or '.'))
        {
            return value;
        }

        ValueParseResult<Length> length = OoxmlValues.ParseUniversalMeasure(text, positiveOnly: false);
        return length.HasValue ? ((long)decimal.Round((decimal)length.Value.Emu / emuPerUnit, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) : value;
    }

    private static FrozenDictionary<(string NamespaceUri, string Element, string Attribute), ValueKind> BuildTable()
    {
        var table = new Dictionary<(string NamespaceUri, string Element, string Attribute), ValueKind>();

        Add(ValueKind.Percentage, DrawingMl, "a", "alphaRepl");
        Add(ValueKind.Percentage, DrawingMl, "amt", "alphaModFix tint");
        Add(ValueKind.Percentage, DrawingMl, "l t r b", "fillRect fillToRect srcRect tileRect");
        Add(ValueKind.Percentage, DrawingMl, "r g b", "scrgbClr");
        Add(ValueKind.Percentage, DrawingMl, "baseline", "defRPr endParaRPr rPr");
        Add(ValueKind.Percentage, DrawingMl, "bright contrast", "lum");
        Add(ValueKind.Percentage, DrawingMl, "d sp", "ds");
        Add(ValueKind.Percentage, DrawingMl, "endA endPos stA stPos", "reflection");
        Add(ValueKind.Percentage, DrawingMl, "fontScale lnSpcReduction", "normAutofit");
        Add(ValueKind.Percentage, DrawingMl, "lim", "miter");
        Add(ValueKind.Percentage, DrawingMl, "sat lum", "hsl hslClr");
        Add(ValueKind.Percentage, DrawingMl, "pos", "gs");
        Add(ValueKind.Percentage, DrawingMl, "sx sy", "outerShdw reflection tile xfrm");
        Add(ValueKind.Percentage, DrawingMl, "thresh", "alphaBiLevel biLevel");
        Add(ValueKind.Percentage, DrawingMl, "tx ty", "relOff");
        Add(
            ValueKind.Percentage,
            DrawingMl,
            "val",
            "alpha alphaMod alphaOff blue blueMod blueOff buSzPct green greenMod greenOff hueMod lum lumMod lumOff red redMod redOff sat satMod satOff shade spcPct tint");
        Add(ValueKind.Percentage, DrawingMl, "zoom", "camera");
        Add(ValueKind.Percentage, PresentationMl, "accel decel spd", "cTn");
        Add(ValueKind.Percentage, PresentationMl, "r g b", "rgb");
        Add(ValueKind.Percentage, PresentationMl, "s l", "hsl");
        Add(ValueKind.Percentage, PresentationMl, "serverZoom", "presentation");
        Add(ValueKind.Percentage, PresentationMl, "sz", "restoredLeft restoredTop");
        Add(ValueKind.Percentage, PresentationMl, "tm", "tav");
        Add(ValueKind.Percentage, PresentationMl, "val", "tmPct");
        Add(ValueKind.Percentage, PresentationMl, "vol", "cMediaNode");
        Add(ValueKind.Percentage, PresentationMl, "x y", "by from rCtr to");
        Add(
            ValueKind.Percentage,
            Diagram,
            "custLinFactNeighborX custLinFactNeighborY custLinFactX custLinFactY custRadScaleInc custRadScaleRad custScaleX custScaleY",
            "prSet");
        Add(ValueKind.WholePercentage, Chart, "val", "bubbleScale depthPercent gapDepth gapWidth hPercent holeSize lblOffset overlap secondPieSize thickness");
        Add(ValueKind.OnOff, DrawingMl, "val", "rtl");
        Add(
            ValueKind.OnOff,
            Math,
            "val",
            "aln alnScr degHide diff dispDef grow hideBot hideLeft hideRight hideTop lit maxDist noBreak nor objDist opEmu plcHide show smallFrac strikeBLTR strikeH strikeTLBR strikeV subHide supHide transp wrapRight zeroAsc zeroDesc zeroWid");
        Add(ValueKind.GraphicDataUri, DrawingMl, "uri", "graphicData");

        Add(ValueKind.Length, DrawingMl, "l t r b", "rect");
        Add(ValueKind.Length, DrawingMl, "wR hR", "arcTo");
        Add(ValueKind.Length, DrawingMl, "minR maxR", "ahPolar");
        Add(ValueKind.Length, DrawingMl, "minX maxX minY maxY", "ahXY");
        Add(ValueKind.Length, DrawingMl, "x y", "pos pt anchor chOff off");
        Add(ValueKind.Length, DrawingMl, "dx dy dz", "norm up");
        Add(ValueKind.Length, DrawingMl, "h", "tr");
        Add(ValueKind.Length, DrawingMl, "rad", "alphaOutset");
        Add(ValueKind.Length, DrawingMl, "tx ty", "tile xfrm");
        Add(ValueKind.Length, DrawingMl, "w", "gridCol");
        Add(ValueKind.Length, DrawingMl, "z", "anchor flatTx sp3d");
        Add(ValueKind.Length, DrawingMl, "lIns tIns rIns bIns", "bodyPr");
        Add(ValueKind.Length, DrawingMl, "defTabSz", "defPPr lvl1pPr lvl2pPr lvl3pPr lvl4pPr lvl5pPr lvl6pPr lvl7pPr lvl8pPr lvl9pPr pPr");
        Add(ValueKind.Length, DrawingMl, "marL marT marR marB", "tcPr");
        Add(ValueKind.Length, DrawingMl, "pos", "tab");
        Add(ValueKind.Length, Diagram, "z", "sp3d");
        Add(ValueKind.Length, PresentationMl, "x y", "origin pos");
        Add(ValueKind.Length, PresentationMl, "pos", "guide");
        Add(ValueKind.TextLength, DrawingMl, "spc", "defRPr endParaRPr rPr");
        return table.ToFrozenDictionary();

        void Add(ValueKind kind, string namespaceUri, string attributes, string elements)
        {
            foreach (string element in elements.Split(' '))
            {
                foreach (string attribute in attributes.Split(' '))
                {
                    table.Add((namespaceUri, element, attribute), kind);
                }
            }
        }
    }
}
