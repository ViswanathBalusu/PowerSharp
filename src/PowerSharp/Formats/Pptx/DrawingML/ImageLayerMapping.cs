// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Maps the <c>a14:imgProps</c> extension of <c>a:blip</c> ([MS-ODRAWXML] 2.3.1.9, extension URI <c>{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}</c>) to an <see cref="ImageLayerInfo"/> and back
/// (spec 10 FR-FMT-054, SR-FMT-033).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="BlipReader"/> hands over the <c>a:ext</c> element as the raw XML of the file. The first <c>a14:imgProps</c> in it gives its first <c>a14:imgLayer</c>: the
/// <c>r:embed</c> of the original image (resolved by the caller, so that a relationship that leads nowhere is reported by it) and the <c>a14:imgEffect</c> children in document order. Each
/// <c>a14:imgEffect</c> holds one child that names the effect: the 22 artistic effects (<see cref="ArtisticEffect"/>, the one integer parameter as <see cref="ArtisticEffect.Level"/>
/// clamped to its type, the transparency), <c>a14:brightnessContrast</c>, <c>a14:saturation</c>, <c>a14:colorTemperature</c>, <c>a14:sharpenSoften</c> and <c>a14:backgroundRemoval</c> with its
/// foreground and background marks. An absent optional attribute reads as the default of the schema; a required one that is absent, or a value that is not of its type, is reported by the
/// value reader (PS0410, PS0411) at the extension. <c>a14:imgEffect@visible</c> maps to <see cref="ImageLayerEffect.Visible"/>. An <c>a14:imgEffect</c> with no child of a known name,
/// and every other element, is not mapped; it stays in the verbatim extension. More than <see cref="MaxEffects"/> effects, or <see cref="MaxMarks"/> marks of a kind, are not mapped, with PS1011.
/// </para>
/// <para>
/// <b>Preserved verbatim.</b> The layer carries the extension as the file wrote it; <see cref="BlipWriter"/> gives it back, with the relationship of the original image in the part that
/// is written, as long as <see cref="ImageLayerInfo.Effects"/> are the ones that were read (spec 10 section 3, invariant 5: the layer is kept, removed or replaced as a whole).
/// </para>
/// <para>
/// <b>Writing.</b> A layer without the verbatim extension, or whose effects changed, is written from its records: every attribute of an effect is written, in schema order, with
/// a value that is clamped to its type. A layer whose original image the save does not write is not written.
/// </para>
/// </remarks>
internal static class ImageLayerMapping
{
    /// <summary>The most effects of one layer that are mapped.</summary>
    internal const int MaxEffects = 64;

    /// <summary>The most foreground marks, and the most background marks, of one background removal that are mapped.</summary>
    internal const int MaxMarks = 1024;

    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string R = PptxNames.Relationships;
    private const string Prefix = "a14";

    private static readonly PptxValueReader.PercentageRange s_saturation = new("ST_SaturationAmount", 0, 400_000);

    // The raw XML of an extension is well-formed and has no document type declaration; it is looked into with the framework reader, as the other extensions are.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    // ---- reading -------------------------------------------------------------------------------------------------------------------------

    /// <summary>Reads the <c>a14:imgProps</c> extension of a blip.</summary>
    /// <param name="reader">The reader of the part, which locates the diagnostics at the extension that it has just read.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="extensionXml">The <c>a:ext</c> element as raw XML.</param>
    /// <param name="resolveOriginal">Gives the image that an <c>r:embed</c> leads to, or <see langword="null"/>; it is called once, with <see langword="null"/> when the layer names no original.</param>
    /// <returns>The layer, or <see langword="null"/> when the XML has no <c>a14:imgProps</c> or cannot be read on its own, which keeps the extension as one that is only preserved.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static ImageLayerInfo? Read(PptxPartReader reader, PptxValueReader values, string extensionXml, Func<string?, ImageReference?> resolveOriginal)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(extensionXml);
        ArgumentNullException.ThrowIfNull(resolveOriginal);
        try
        {
            using var text = new StringReader(extensionXml);
            using var xml = XmlReader.Create(text, s_rawSettings);
            while (xml.Read())
            {
                if (IsA14(xml, "imgProps"))
                {
                    return ReadProperties(reader, values, xml, extensionXml, resolveOriginal);
                }
            }
        }
        catch (XmlException)
        {
            // Raw XML whose prefixes are not declared in it cannot be looked into; the extension is preserved as it is.
        }

        return null;
    }

    private static ImageLayerInfo ReadProperties(PptxPartReader reader, PptxValueReader values, XmlReader xml, string extensionXml, Func<string?, ImageReference?> resolveOriginal)
    {
        string? embed = null;
        var effects = new List<ImageLayerEffect>();
        bool hasLayer = false;
        if (!xml.IsEmptyElement)
        {
            int depth = xml.Depth;
            while (NextChild(xml, depth))
            {
                if (!hasLayer && IsA14(xml, "imgLayer"))
                {
                    hasLayer = true;
                    embed = xml.GetAttribute("embed", OoxmlNamespaces.RelationshipsTransitional) ?? xml.GetAttribute("embed", OoxmlNamespaces.RelationshipsStrict);
                    ReadEffects(reader, values, xml, effects);
                }
            }
        }

        var layer = new ImageLayerInfo(resolveOriginal(embed), effects);
        return layer with { Payload = new ImageLayerPayload(extensionXml, layer.Effects) };
    }

    private static void ReadEffects(PptxPartReader reader, PptxValueReader values, XmlReader xml, List<ImageLayerEffect> effects)
    {
        if (xml.IsEmptyElement)
        {
            return;
        }

        bool reported = false;
        int depth = xml.Depth;
        while (NextChild(xml, depth))
        {
            if (!IsA14(xml, "imgEffect"))
            {
                continue;
            }

            if (effects.Count >= MaxEffects)
            {
                ReportSkipped(reader, ref reported);
                continue;
            }

            if (ReadEffect(reader, values, xml) is { } effect)
            {
                effects.Add(effect);
            }
        }
    }

    // One a14:imgEffect: the first child of a known name gives the effect; the element has none that the model holds when the result is null.
    private static ImageLayerEffect? ReadEffect(PptxPartReader reader, PptxValueReader values, XmlReader xml)
    {
        bool visible = true;
        if (xml.GetAttribute("visible") is { } visibleText && values.TryParseBoolean(visibleText, "visible", out bool parsed, isAttribute: true))
        {
            visible = parsed;
        }

        ImageLayerEffect? effect = null;
        if (!xml.IsEmptyElement)
        {
            int depth = xml.Depth;
            while (NextChild(xml, depth))
            {
                if (effect is null && string.Equals(xml.NamespaceURI, A14, StringComparison.Ordinal))
                {
                    effect = ReadKnownEffect(reader, values, xml);
                }
            }
        }

        return effect is null || visible ? effect : effect with { Visible = false };
    }

    private static ImageLayerEffect? ReadKnownEffect(PptxPartReader reader, PptxValueReader values, XmlReader xml)
    {
        switch (xml.LocalName)
        {
            case "brightnessContrast":
                return new BrightnessContrastCorrection(
                    ReadPercentage(values, xml, "bright", PercentageType.FixedPercentage, Ratio.Zero),
                    ReadPercentage(values, xml, "contrast", PercentageType.FixedPercentage, Ratio.Zero));
            case "saturation":
                return new SaturationCorrection(ReadSaturation(values, xml));
            case "colorTemperature":
                return new ColorTemperatureCorrection(ReadInteger(values, xml, "colorTemp", 1_500, 11_500, 6_500));
            case "sharpenSoften":
                return new SharpenSoftenCorrection(ReadPercentage(values, xml, "amount", PercentageType.FixedPercentage, Ratio.Zero));
            case "backgroundRemoval":
                return ReadBackgroundRemoval(reader, values, xml);
            default:
                break;
        }

        if (!ArtisticEffectTable.TryGetKind(xml.LocalName, out ArtisticEffectKind kind))
        {
            return null;
        }

        ArtisticEffectTable.Entry entry = ArtisticEffectTable.Get(kind);
        Ratio? transparency = entry.DefaultTransparency is { } fallback ? ReadPercentage(values, xml, "trans", PercentageType.PositiveFixedPercentage, fallback) : null;
        int level = ReadInteger(values, xml, entry.Parameter, 0, entry.Max, entry.DefaultLevel);
        return new ArtisticEffect(kind, transparency, level);
    }

    private static BackgroundRemoval ReadBackgroundRemoval(PptxPartReader reader, PptxValueReader values, XmlReader xml)
    {
        Ratio top = ReadRequiredPercentage(values, xml, "t");
        Ratio bottom = ReadRequiredPercentage(values, xml, "b");
        Ratio left = ReadRequiredPercentage(values, xml, "l");
        Ratio right = ReadRequiredPercentage(values, xml, "r");
        var foreground = new List<BackgroundRemovalMark>();
        var background = new List<BackgroundRemovalMark>();
        bool reported = false;
        if (!xml.IsEmptyElement)
        {
            int depth = xml.Depth;
            while (NextChild(xml, depth))
            {
                if (!string.Equals(xml.NamespaceURI, A14, StringComparison.Ordinal))
                {
                    continue;
                }

                List<BackgroundRemovalMark>? target = xml.LocalName switch
                {
                    "foregroundMark" => foreground,
                    "backgroundMark" => background,
                    _ => null,
                };

                if (target is null)
                {
                    continue;
                }

                if (target.Count >= MaxMarks)
                {
                    ReportSkipped(reader, ref reported);
                    continue;
                }

                target.Add(new BackgroundRemovalMark(
                    ReadRequiredPercentage(values, xml, "x1"),
                    ReadRequiredPercentage(values, xml, "y1"),
                    ReadRequiredPercentage(values, xml, "x2"),
                    ReadRequiredPercentage(values, xml, "y2")));
            }
        }

        return new BackgroundRemoval(top, bottom, left, right, foreground, background);
    }

    private static Ratio ReadPercentage(PptxValueReader values, XmlReader xml, string attribute, PercentageType type, Ratio fallback)
    {
        string? text = xml.GetAttribute(attribute);
        return text is not null && values.TryParsePercentage(text, attribute, type, out Ratio value, isAttribute: true) ? value : fallback;
    }

    private static Ratio ReadRequiredPercentage(PptxValueReader values, XmlReader xml, string attribute)
    {
        return values.TryParsePercentage(xml.GetAttribute(attribute), attribute, PercentageType.PositiveFixedPercentage, out Ratio value, required: true, isAttribute: true) ? value : Ratio.Zero;
    }

    // ST_SaturationAmount: 0 to 400 percent, 100 percent when absent.
    private static Ratio ReadSaturation(PptxValueReader values, XmlReader xml)
    {
        string? text = xml.GetAttribute("sat");
        return text is not null && values.TryParsePercentage(text, "sat", s_saturation, out Ratio value, isAttribute: true) ? value : Ratio.One;
    }

    private static int ReadInteger(PptxValueReader values, XmlReader xml, string attribute, int min, int max, int fallback)
    {
        string? text = xml.GetAttribute(attribute);
        return text is not null && values.TryParseInteger(text, attribute, min, max, out long value, isAttribute: true) ? (int)value : fallback;
    }

    private static void ReportSkipped(PptxPartReader reader, ref bool reported)
    {
        if (!reported)
        {
            reported = true;
            reader.Report(DiagnosticDescriptors.ImageEffectCombinationApproximatedOrSkipped, default, "image-layer-effects");
        }
    }

    private static bool IsA14(XmlReader xml, string localName)
    {
        return xml.NodeType == XmlNodeType.Element
            && string.Equals(xml.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(xml.NamespaceURI, A14, StringComparison.Ordinal);
    }

    // Moves to the next child element of the element at the depth; false, with the reader on the end tag of that element, when there is none. The element must not be empty.
    private static bool NextChild(XmlReader xml, int depth)
    {
        while (xml.Read())
        {
            if (xml.Depth <= depth)
            {
                return false;
            }

            if (xml.NodeType == XmlNodeType.Element && xml.Depth == depth + 1)
            {
                return true;
            }
        }

        return false;
    }

    // ---- writing -------------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes <c>a14:imgProps</c> with its <c>a14:imgLayer</c> and <c>a14:imgEffect</c> children from the records of a layer, inside the <c>a:ext</c> that the caller started.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="embedId">The identifier of the relationship to the original image in the part that is written.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, ImageLayerInfo layer, string embedId)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(embedId);
        XmlWriter xml = writer.Writer;
        xml.WriteStartElement(Prefix, "imgProps", A14);
        xml.WriteStartElement(Prefix, "imgLayer", A14);
        xml.WriteAttributeString("r", "embed", R, embedId);
        foreach (ImageLayerEffect effect in layer.Effects)
        {
            WriteEffect(xml, writer.Syntax, effect);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteEffect(XmlWriter xml, OoxmlValueSyntax syntax, ImageLayerEffect effect)
    {
        xml.WriteStartElement(Prefix, "imgEffect", A14);
        if (!effect.Visible)
        {
            xml.WriteAttributeString("visible", "0");
        }

        switch (effect)
        {
            case ArtisticEffect artistic:
                ArtisticEffectTable.Entry entry = ArtisticEffectTable.Get(artistic.Kind);
                xml.WriteStartElement(Prefix, entry.Element, A14);
                if (entry.DefaultTransparency is not null)
                {
                    WritePercentage(xml, syntax, "trans", artistic.Transparency ?? entry.DefaultTransparency.Value, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
                }

                WriteInteger(xml, entry.Parameter, artistic.Level, 0, entry.Max);
                xml.WriteEndElement();
                break;
            case BrightnessContrastCorrection brightnessContrast:
                xml.WriteStartElement(Prefix, "brightnessContrast", A14);
                WritePercentage(xml, syntax, "bright", brightnessContrast.Brightness, PercentageType.FixedPercentage, -Ratio.UnitsPerWhole, Ratio.UnitsPerWhole);
                WritePercentage(xml, syntax, "contrast", brightnessContrast.Contrast, PercentageType.FixedPercentage, -Ratio.UnitsPerWhole, Ratio.UnitsPerWhole);
                xml.WriteEndElement();
                break;
            case SaturationCorrection saturation:
                xml.WriteStartElement(Prefix, "saturation", A14);
                WritePercentage(xml, syntax, "sat", saturation.Saturation, PercentageType.Percentage, 0, 400_000);
                xml.WriteEndElement();
                break;
            case ColorTemperatureCorrection temperature:
                xml.WriteStartElement(Prefix, "colorTemperature", A14);
                WriteInteger(xml, "colorTemp", temperature.Kelvin, 1_500, 11_500);
                xml.WriteEndElement();
                break;
            case SharpenSoftenCorrection sharpenSoften:
                xml.WriteStartElement(Prefix, "sharpenSoften", A14);
                WritePercentage(xml, syntax, "amount", sharpenSoften.Amount, PercentageType.FixedPercentage, -Ratio.UnitsPerWhole, Ratio.UnitsPerWhole);
                xml.WriteEndElement();
                break;
            case BackgroundRemoval removal:
                WriteBackgroundRemoval(xml, syntax, removal);
                break;
            default:
                throw new ArgumentException("The image layer effect is not one of the records of chapter 10.", nameof(effect));
        }

        xml.WriteEndElement();
    }

    private static void WriteBackgroundRemoval(XmlWriter xml, OoxmlValueSyntax syntax, BackgroundRemoval removal)
    {
        xml.WriteStartElement(Prefix, "backgroundRemoval", A14);
        WritePercentage(xml, syntax, "t", removal.Top, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
        WritePercentage(xml, syntax, "b", removal.Bottom, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
        WritePercentage(xml, syntax, "l", removal.Left, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
        WritePercentage(xml, syntax, "r", removal.Right, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
        WriteMarks(xml, syntax, "foregroundMark", removal.ForegroundMarks);
        WriteMarks(xml, syntax, "backgroundMark", removal.BackgroundMarks);
        xml.WriteEndElement();
    }

    private static void WriteMarks(XmlWriter xml, OoxmlValueSyntax syntax, string element, IReadOnlyList<BackgroundRemovalMark> marks)
    {
        foreach (BackgroundRemovalMark mark in marks)
        {
            xml.WriteStartElement(Prefix, element, A14);
            WritePercentage(xml, syntax, "x1", mark.X1, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
            WritePercentage(xml, syntax, "y1", mark.Y1, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
            WritePercentage(xml, syntax, "x2", mark.X2, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
            WritePercentage(xml, syntax, "y2", mark.Y2, PercentageType.PositiveFixedPercentage, 0, Ratio.UnitsPerWhole);
            xml.WriteEndElement();
        }
    }

    // A value outside the range of its type is clamped to it, as the other writers of values do.
    private static void WritePercentage(XmlWriter xml, OoxmlValueSyntax syntax, string name, Ratio value, PercentageType type, int min, int max)
    {
        Span<char> buffer = stackalloc char[32];
        var clamped = new Ratio(Math.Clamp(value.Units, min, max));
        _ = OoxmlValues.TryFormatPercentage(clamped, type, syntax, buffer, out int written, out _);
        xml.WriteAttributeString(name, buffer[..written].ToString());
    }

    private static void WriteInteger(XmlWriter xml, string name, int value, int min, int max)
    {
        xml.WriteAttributeString(name, Math.Clamp(value, min, max).ToString(CultureInfo.InvariantCulture));
    }
}
