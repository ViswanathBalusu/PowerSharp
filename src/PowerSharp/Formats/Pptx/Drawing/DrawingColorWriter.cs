// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// Writes a <see cref="ColorSpec"/> as the color choice element it was read from (<c>EG_ColorChoice</c>: <c>a:srgbClr</c>, <c>a:scrgbClr</c>, <c>a:hslClr</c>,
/// <c>a:sysClr</c>, <c>a:schemeClr</c> and <c>a:prstClr</c>; spec 04 section 5.1, SR-CORE-001 to SR-CORE-006, SR-CORE-011, SR-CORE-012), the exact inverse of
/// <see cref="DrawingColorReader"/>, so that themes, fills, text and charts write colors with the same code.
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="WriteChoice"/> writes one element, as a child of the element that the <see cref="PptxXmlWriter"/> has open (<c>a:solidFill</c>, <c>a:bgClr</c>,
/// <c>a:gs</c>, <c>a:dk1</c>, and so on); the caller starts and ends the parent. The element is written with the prefix that the root of the part declares
/// (<c>a</c> by default) and never carries a namespace declaration of its own (SR-CORE-011). The namespace is the one that the root declares for the prefix: the
/// Transitional name that the model uses, which the layer that owns Strict translation maps when it is the target (see <see cref="PptxXmlWriter"/>). What follows the
/// conformance class of the writer is the value syntax: <c>a:scrgbClr</c> and <c>a:hslClr</c> percentages are integers in Transitional and in the first edition of ECMA-376
/// and percent strings in Strict (SR-CORE-002).
/// </para>
/// <para>
/// <b>Models.</b> The attributes are written in schema order (SR-CORE-012), each through the codecs of <see cref="PptxXmlWriter"/>.
/// </para>
/// <list type="table">
/// <listheader><term>Spec</term><description>Writing</description></listheader>
/// <item><term><see cref="ColorKind.Srgb"/></term><description><c>a:srgbClr val</c> as six uppercase hex digits (SR-CORE-001).</description></item>
/// <item><term><see cref="ColorKind.ScRgb"/></term><description><c>a:scrgbClr r g b</c> as <c>ST_Percentage</c>.</description></item>
/// <item><term><see cref="ColorKind.Hsl"/></term><description><c>a:hslClr hue sat lum</c>: <c>hue</c> as <c>ST_PositiveFixedAngle</c> (normalized to 0 up to 360 degrees), <c>sat</c> and <c>lum</c> as <c>ST_Percentage</c>.</description></item>
/// <item><term><see cref="ColorKind.System"/></term><description><c>a:sysClr val lastClr</c>. <c>lastClr</c> is the <see cref="ColorSpec.LastColor"/> when the spec has one; a color that has none (created through the API) gets the value of the built-in table of spec 04 section 6.11 (SR-CORE-004).</description></item>
/// <item><term><see cref="ColorKind.Scheme"/></term><description><c>a:schemeClr val</c> as the schema token (SR-CORE-005).</description></item>
/// <item><term><see cref="ColorKind.Preset"/></term><description><c>a:prstClr val</c> as the token of the stored member, so that an alias spelling read from a file is written back unchanged (SR-CORE-006); in a first-edition write a token that the first edition lacks is replaced by the first-edition token with the same RGB value (SR-CORE-071, <c>DrawingColorWriter.Compatibility.cs</c>).</description></item>
/// </list>
/// <para>
/// <b>Unknown content.</b> A system, scheme or preset color whose token is not in the schema is written with the raw token as <c>val</c>, and a system color keeps its
/// <c>lastClr</c> as it has it. A spec of kind <see cref="ColorKind.Unknown"/> is one of two things, which are told apart by the first character of
/// <see cref="ColorSpec.UnknownToken"/>: text that starts with <c>&lt;</c> is a whole element that the reader did not know, written verbatim (SR-CORE-007); any other text is
/// the invalid or missing <c>val</c> of an <c>a:srgbClr</c> and is written back as that attribute, left out when it is empty.
/// </para>
/// <para>
/// <b>Content.</b> What is inside a color element (the transform children, and the opaque children and attributes) is written by <see cref="WriteContent"/>, which the writers of
/// transforms and opaque content attach; this file writes the element and its attributes.
/// </para>
/// </remarks>
internal static partial class DrawingColorWriter
{
    /// <summary>The prefix of the DrawingML namespace in the parts that PowerPoint writes.</summary>
    public const string DefaultPrefix = "a";

    private const string ValAttribute = "val";
    private const string LastColorAttribute = "lastClr";

    // The attributes of each color element in the order of the schema (SR-CORE-012).
    private static readonly PptxAttributeOrder s_valOrder = new(ValAttribute);
    private static readonly PptxAttributeOrder s_scRgbOrder = new("r", "g", "b");
    private static readonly PptxAttributeOrder s_hslOrder = new("hue", "sat", "lum");
    private static readonly PptxAttributeOrder s_systemOrder = new(ValAttribute, LastColorAttribute);

    // The built-in RGB value of each system color, found through the resolver with the default policy so that the table of spec 04 section 6.11 has one owner.
    private static readonly Rgb24[] s_systemLastColors = CreateSystemLastColors();

    /// <summary>
    /// Writes the color choice element of a spec as a child of the element that <paramref name="writer"/> has open.
    /// </summary>
    /// <param name="writer">The part writer, with the parent element open and its start tag not necessarily closed.</param>
    /// <param name="spec">The color to write.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="addMissingLastColor">
    /// <see langword="true"/> (the default) to give a system color without a <see cref="ColorSpec.LastColor"/> the <c>lastClr</c> of the built-in table (SR-CORE-004);
    /// <see langword="false"/> to write only the <c>lastClr</c> that the spec has, which gives back a system color that was read without one as it was.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="spec"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root of the part was not started.</exception>
    public static void WriteChoice(PptxXmlWriter writer, ColorSpec spec, string prefix = DefaultPrefix, bool addMissingLastColor = true)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(prefix);

        switch (spec.Kind)
        {
            case ColorKind.Srgb:
                writer.StartElement(prefix, "srgbClr", s_valOrder);
                writer.WriteHexColor(ValAttribute, spec.Srgb);
                break;
            case ColorKind.ScRgb:
                writer.StartElement(prefix, "scrgbClr", s_scRgbOrder);
                writer.WritePercentage("r", spec.ScRgb.R, PercentageType.Percentage);
                writer.WritePercentage("g", spec.ScRgb.G, PercentageType.Percentage);
                writer.WritePercentage("b", spec.ScRgb.B, PercentageType.Percentage);
                break;
            case ColorKind.Hsl:
                writer.StartElement(prefix, "hslClr", s_hslOrder);
                writer.WriteAngle("hue", spec.Hsl.Hue, AngleType.PositiveFixedAngle);
                writer.WritePercentage("sat", spec.Hsl.Saturation, PercentageType.Percentage);
                writer.WritePercentage("lum", spec.Hsl.Luminance, PercentageType.Percentage);
                break;
            case ColorKind.System:
                WriteSystem(writer, spec, prefix, addMissingLastColor);
                break;
            case ColorKind.Scheme:
                writer.StartElement(prefix, "schemeClr", s_valOrder);
                writer.WriteAttribute(
                    ValAttribute,
                    spec.Scheme == SchemeColor.Unknown ? spec.UnknownToken ?? string.Empty : ColorTokens.GetSchemeToken(spec.Scheme));
                break;
            case ColorKind.Preset:
                writer.StartElement(prefix, "prstClr", s_valOrder);
                writer.WriteAttribute(
                    ValAttribute,
                    spec.Preset == PresetColor.Unknown ? spec.UnknownToken ?? string.Empty : GetPresetToken(writer.Conformance, spec.Preset));
                break;
            default:
                if (WriteUnknown(writer, spec, prefix))
                {
                    return;
                }

                break;
        }

        WriteContent(writer, prefix, spec);
        writer.EndElement();
    }

    /// <summary>
    /// Writes what is inside the color element that has just been started and had its attributes written: the transform children and the opaque content of the spec
    /// (SR-CORE-009, SR-CORE-010, SR-CORE-026). Without an implementation the element is written empty.
    /// </summary>
    /// <param name="writer">The part writer, with the color element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="spec">The color whose element is open.</param>
    static partial void WriteContent(PptxXmlWriter writer, string prefix, ColorSpec spec);

    private static void WriteSystem(PptxXmlWriter writer, ColorSpec spec, string prefix, bool addMissingLastColor)
    {
        writer.StartElement(prefix, "sysClr", s_systemOrder);
        SystemColor color = spec.System;
        writer.WriteAttribute(ValAttribute, color == SystemColor.Unknown ? spec.UnknownToken ?? string.Empty : ColorTokens.GetSystemToken(color));

        // A recorded lastClr is written as it is; one that is missing is filled from the table for a color that has a table entry (SR-CORE-004).
        if (spec.LastColor is { } last)
        {
            writer.WriteHexColor(LastColorAttribute, last);
        }
        else if (addMissingLastColor && (uint)color < (uint)s_systemLastColors.Length)
        {
            writer.WriteHexColor(LastColorAttribute, s_systemLastColors[(int)color]);
        }
    }

    // Writes a spec of kind Unknown. Returns true when the whole element was written (raw XML); false when an a:srgbClr was started and still needs its content.
    private static bool WriteUnknown(PptxXmlWriter writer, ColorSpec spec, string prefix)
    {
        string token = spec.UnknownToken ?? string.Empty;
        if (token.Length > 0 && token[0] == '<')
        {
            // The element as read, with the namespace declarations it needs to stand alone (SR-CORE-007).
            writer.Writer.WriteRaw(token);
            return true;
        }

        writer.StartElement(prefix, "srgbClr", s_valOrder);
        if (token.Length > 0)
        {
            writer.WriteAttribute(ValAttribute, token);
        }

        return false;
    }

    private static Rgb24[] CreateSystemLastColors()
    {
        var context = new BuiltInSystemColors();
        var table = new Rgb24[ColorTokens.SystemColorCount];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = Quantization.ToRgb24(ColorResolver.Resolve(ColorSpec.FromSystem((SystemColor)i), context));
        }

        return table;
    }

    // A color context that has no theme and the default policy for system colors: it resolves a system color to the built-in table of spec 04 section 6.11.
    private sealed class BuiltInSystemColors : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}
