// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// Reads the color choice of a DrawingML element (<c>EG_ColorChoice</c>: <c>a:srgbClr</c>, <c>a:scrgbClr</c>, <c>a:hslClr</c>, <c>a:sysClr</c>,
/// <c>a:schemeClr</c> and <c>a:prstClr</c>) into a <see cref="ColorSpec"/> (spec 04 section 5.1, SR-CORE-001 to SR-CORE-008), so that themes, fills, text
/// and charts read colors with the same code.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="ReadChoice"/> is called with the reader on the start tag of the element that holds the choice (<c>a:solidFill</c>,
/// <c>a:bgClr</c>, <c>a:gs</c>, <c>a:dk1</c>, and so on). It reads the element children, and returns with the reader on the end tag of the parent, or on its
/// start tag when the parent is empty, as the handlers of <see cref="PptxElementHandlerTable"/> expect. The color elements themselves are read through
/// <see cref="PptxValueReader"/>, so values are decoded in the syntax of the package and reported once per part and attribute name (FR-PPTX-031).
/// </para>
/// <para>
/// <b>Models.</b> The attributes map as follows; a diagnostic is reported through the value reader.
/// </para>
/// <list type="table">
/// <listheader><term>Element</term><description>Reading</description></listheader>
/// <item><term><c>a:srgbClr</c></term><description><c>val</c> as <c>ST_HexColorRGB</c>. A missing or invalid value gives an <see cref="ColorKind.Unknown"/> spec that keeps the text of <c>val</c> (empty when missing), with PS0410 for a missing and PS0417 for an invalid value (SR-CORE-001).</description></item>
/// <item><term><c>a:scrgbClr</c></term><description><c>r</c>, <c>g</c> and <c>b</c> as <c>ST_Percentage</c>. A missing or invalid attribute reads as 0 percent with PS0410 (SR-CORE-002).</description></item>
/// <item><term><c>a:hslClr</c></term><description><c>hue</c> as <c>ST_PositiveFixedAngle</c>, <c>sat</c> and <c>lum</c> as <c>ST_Percentage</c>. A missing or invalid attribute reads as 0 with PS0410 (SR-CORE-003).</description></item>
/// <item><term><c>a:sysClr</c></term><description><c>val</c> as a <see cref="SystemColor"/> token and <c>lastClr</c> as <see cref="ColorSpec.LastColor"/>; an invalid <c>lastClr</c> is dropped with PS0417 (SR-CORE-004).</description></item>
/// <item><term><c>a:schemeClr</c></term><description><c>val</c> as a <see cref="SchemeColor"/> token (SR-CORE-005).</description></item>
/// <item><term><c>a:prstClr</c></term><description><c>val</c> as a <see cref="PresetColor"/> token, alias spellings included, so that a writer gives the token back unchanged (SR-CORE-006).</description></item>
/// </list>
/// <para>
/// A <c>val</c> of <c>a:sysClr</c>, <c>a:schemeClr</c> or <c>a:prstClr</c> that is not a token of the schema, in any case but the exact one, gives the
/// <c>Unknown</c> member of its kind with the raw text in <see cref="ColorSpec.UnknownToken"/>; a missing <c>val</c> gives the same with an empty token and PS0410.
/// The reader does not report an unknown token itself: it is kept, and the resolver reports it (PS0402) when the color is used.
/// </para>
/// <para>
/// <b>Choices.</b> The first element child is the choice. An element that is not one of the six models, whatever its namespace, becomes a spec of kind
/// <see cref="ColorKind.Unknown"/> whose <see cref="ColorSpec.UnknownToken"/> is the whole element as XML (SR-CORE-007). Every element child after the first
/// is reported with PS0406 and handed to the preservation sink as raw XML, with its position among the element children of the parent (SR-CORE-008); the sink
/// is the one of the model node that owns the parent, usually its <see cref="McePreservationAdapter"/>, whose <see cref="IMcePreservationSink.OnIgnoredElement"/> keeps
/// the element in front of the child at that position.
/// </para>
/// <para>
/// <b>Content of a color element.</b> <see cref="ReadTransforms"/> reads what is inside a color element once its attributes are in the spec: the transform
/// children (<c>DrawingColorReader.Transforms.cs</c>, SR-CORE-009, SR-CORE-020 to SR-CORE-026), and the children and attributes it does not know, which are kept as
/// opaque content (<c>DrawingColorReader.Opaque.cs</c>, SR-CORE-010, FR-CORE-136). The reader is of the processed view of chapter 06, so content that markup compatibility
/// leaves out is not seen here.
/// </para>
/// <para>
/// <b>Value syntax.</b> Every percentage is decoded by <see cref="PptxValueReader"/>, which takes the <see cref="OoxmlValueSyntax"/> of the load from
/// <see cref="PptxReadContext.ValueSyntax"/>: Transitional (which includes the first edition of ECMA-376) reads the integer form (<c>75000</c>) and the percent-sign form
/// (<c>75%</c>) without a note, and Strict reads both but notes the integer form with PS0412, because only the percent-sign form is canonical there (SR-CORE-041, SR-CORE-070).
/// </para>
/// </remarks>
internal static partial class DrawingColorReader
{
    private const string SrgbClr = "srgbClr";
    private const string ScrgbClr = "scrgbClr";
    private const string HslClr = "hslClr";
    private const string SysClr = "sysClr";
    private const string SchemeClr = "schemeClr";
    private const string PrstClr = "prstClr";
    private const string ValAttribute = "val";

    // PS0406 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares its PS04xx codes the same way.
    private static readonly DiagnosticDescriptor s_extraColorElement = new(
        DiagnosticCode.Parse("PS0406", CultureInfo.InvariantCulture),
        "ExtraColorElement",
        DiagnosticSeverity.Info,
        DiagnosticCategory.UnexpectedContent,
        CompositeFormatTemplate.Parse("More than one color choice where one is allowed; the first is used, the others preserved."),
        "ps0406");

    /// <summary>
    /// Reads the color choice of the element that the reader is on: the first element child as a <see cref="ColorSpec"/>, and every further child to the
    /// preservation sink with PS0406.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the element that holds the choice. On return it is on the end tag of that element, or on its start tag when it is empty.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>, which decodes the attributes and reports their faults.</param>
    /// <param name="extraChoices">
    /// The sink of the model node that owns the parent, which receives each choice after the first as raw XML with <see cref="IMcePreservationSink.OnIgnoredElement"/>, or
    /// <see langword="null"/> to drop them (PS0406 is reported either way).
    /// </param>
    /// <returns>The spec of the first element child, or <see langword="null"/> when the element has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public static ColorSpec? ReadChoice(PptxPartReader reader, PptxValueReader values, IMcePreservationSink? extraChoices = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(values);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the element that holds the color choice.", nameof(reader));
        }

        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            return null;
        }

        ColorSpec? choice = null;
        int index = 0;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (choice is null && IsColorModel(reader))
            {
                choice = ReadColorElement(reader, values);
            }
            else
            {
                if (choice is not null)
                {
                    reader.Report(s_extraColorElement);
                }

                // Raw XML of the whole element; the reader is then on the node after it, which the walk handles next.
                string xml = reader.ReadOuterXml();
                onNextNode = true;
                if (choice is null)
                {
                    choice = ColorSpec.FromUnknown(xml);
                }
                else
                {
                    extraChoices?.OnIgnoredElement(xml, index);
                }
            }

            index++;
        }

        return choice;
    }

    /// <summary>
    /// Attaches the reading of the transform children of a color element (SR-CORE-009, SR-CORE-020 to SR-CORE-026). The reader is on the start tag of the
    /// color element, whose attributes have been read into <paramref name="spec"/>. An implementation reads the children and replaces <paramref name="spec"/>
    /// with a spec that has the transforms; it may leave the reader anywhere inside the element, because the caller moves it to the end of the element.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the color element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="spec">The spec read from the attributes of the element.</param>
    static partial void ReadTransforms(PptxPartReader reader, PptxValueReader values, ref ColorSpec spec);

    // True when the element the reader is on is one of the six color models, in the DrawingML namespace.
    internal static bool IsColorModel(PptxPartReader reader)
    {
        if (!string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal))
        {
            return false;
        }

        return reader.LocalName is SrgbClr or ScrgbClr or HslClr or SysClr or SchemeClr or PrstClr;
    }

    // Reads a color element of one of the six models: its attributes into the spec, then its content, and leaves the reader on its end tag.
    internal static ColorSpec ReadColorElement(PptxPartReader reader, PptxValueReader values)
    {
        int depth = reader.Depth;
        ColorSpec spec = reader.LocalName switch
        {
            SrgbClr => ReadSrgb(reader, values),
            ScrgbClr => ReadScRgb(reader, values),
            HslClr => ReadHsl(values),
            SysClr => ReadSystem(reader, values),
            SchemeClr => ReadScheme(reader, values),
            _ => ReadPreset(reader, values),
        };

        ReadTransforms(reader, values, ref spec);
        FinishElement(reader, depth);
        return spec;
    }

    private static ColorSpec ReadSrgb(PptxPartReader reader, PptxValueReader values)
    {
        // PS0410 for a missing value and PS0417 for one that is not six hex digits; either way the text is kept.
        return values.TryReadHexColor(ValAttribute, out Rgb24 color, required: true)
            ? ColorSpec.FromSrgb(color)
            : ColorSpec.FromUnknown(reader.GetAttribute(ValAttribute) ?? string.Empty);
    }

    private static ColorSpec ReadScRgb(PptxPartReader reader, PptxValueReader values)
    {
        values.ReportNonFinite(reader, "r", "g", "b");

        // A missing or invalid component is 0 percent, with PS0410.
        _ = values.TryReadPercentage("r", PercentageType.Percentage, out Ratio r, required: true);
        _ = values.TryReadPercentage("g", PercentageType.Percentage, out Ratio g, required: true);
        _ = values.TryReadPercentage("b", PercentageType.Percentage, out Ratio b, required: true);
        return ColorSpec.FromScRgb(r, g, b);
    }

    private static ColorSpec ReadHsl(PptxValueReader values)
    {
        _ = values.TryReadAngle("hue", AngleType.PositiveFixedAngle, out Angle hue, required: true);
        _ = values.TryReadPercentage("sat", PercentageType.Percentage, out Ratio saturation, required: true);
        _ = values.TryReadPercentage("lum", PercentageType.Percentage, out Ratio luminance, required: true);
        return ColorSpec.FromHsl(hue, saturation, luminance);
    }

    private static ColorSpec ReadSystem(PptxPartReader reader, PptxValueReader values)
    {
        string token = ReadToken(reader, values);
        Rgb24? lastColor = values.TryReadHexColor("lastClr", out Rgb24 last) ? last : null;
        SystemColor color = ColorTokens.GetSystemColor(token);
        return color == SystemColor.Unknown
            ? ColorSpec.FromUnknownToken(ColorKind.System, token, lastColor)
            : ColorSpec.FromSystem(color, lastColor);
    }

    private static ColorSpec ReadScheme(PptxPartReader reader, PptxValueReader values)
    {
        string token = ReadToken(reader, values);
        SchemeColor color = ColorTokens.GetSchemeColor(token);
        return color == SchemeColor.Unknown
            ? ColorSpec.FromUnknownToken(ColorKind.Scheme, token)
            : ColorSpec.FromScheme(color);
    }

    private static ColorSpec ReadPreset(PptxPartReader reader, PptxValueReader values)
    {
        string token = ReadToken(reader, values);
        PresetColor color = PresetColors.FromToken(token);
        return color == PresetColor.Unknown
            ? ColorSpec.FromUnknownToken(ColorKind.Preset, token)
            : ColorSpec.FromPreset(color);
    }

    // The val token of an enumeration attribute as written: it is not an ST_Xstring, so its _xHHHH_ escapes stay as they are. The value reader reports a missing
    // attribute (PS0410); the token is then empty.
    private static string ReadToken(PptxPartReader reader, PptxValueReader values)
    {
        return values.TryReadString(ValAttribute, out _, required: true)
            ? reader.GetAttribute(ValAttribute) ?? string.Empty
            : string.Empty;
    }

    // Moves the reader to the end tag of the element that started at the depth, or leaves it on the start tag of an empty element; whatever of the content
    // is left unread is skipped.
    private static void FinishElement(PptxPartReader reader, int depth)
    {
        _ = reader.MoveToElement();
        if (reader.Depth == depth && reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement)
        {
            return;
        }

        while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (!reader.Read())
            {
                return;
            }
        }
    }
}
