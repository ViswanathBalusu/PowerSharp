// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.Parts;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>
/// Reads and writes the two extensions of <c>p:presentationPr</c> that hold image settings ([MS-PPTX] 2.2.7, SR-IMG-031, SR-IMG-032): <c>p14:defaultImageDpi</c> and
/// <c>p14:discardImageEditData</c>. They are the delegates of the rows of <see cref="PptxExtensions"/>, whose owner is the <see cref="Presentation"/>.
/// </summary>
/// <remarks>
/// <para>
/// An extension is written when the presentation declares its value, so a value that the file wrote is written back also when it is the default, and a new presentation writes
/// neither. The third image setting, <c>p:presentation@autoCompressPictures</c> (SR-IMG-030), is an attribute that <see cref="PresentationPartReader"/> and
/// <see cref="PresentationPartWriter"/> map with the others under the same rule.
/// </para>
/// <para>
/// <c>p14:defaultImageDpi@val</c> is an <c>xsd:unsignedInt</c>; a value above <see cref="int.MaxValue"/> reads as that value, with the diagnostic of the value reader. An extension
/// without a usable value declares nothing, except that <c>p14:discardImageEditData</c> without <c>val</c> reads as <see langword="true"/>, as the other switches of the namespace do.
/// </para>
/// </remarks>
internal static class ImageSettingsMapping
{
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string Prefix = "p14";
    private const string DefaultImageDpiName = "defaultImageDpi";
    private const string DiscardImageEditDataName = "discardImageEditData";

    private static readonly PptxAttributeOrder s_valOrder = new("val");

    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Reads <c>p14:defaultImageDpi</c> ({D31A062A-…}).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void ReadDefaultImageDpi(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ReadElement(context, reader, owner, DefaultImageDpiName, (settings, values, text) =>
        {
            if (values.TryParseInteger(text, "p14:defaultImageDpi/@val", 0, int.MaxValue, out long dpi))
            {
                settings.DefaultImageDpi = (int)dpi;
            }
        });
    }

    /// <summary>Writes <c>p14:defaultImageDpi</c>.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void WriteDefaultImageDpi(PptxXmlWriter writer, object owner)
    {
        writer.StartElement(Prefix, DefaultImageDpiName, s_valOrder);
        writer.WriteInt64("val", Settings(owner).DefaultImageDpi ?? 0);
        writer.EndElement();
    }

    /// <summary>Tells whether the presentation declares a default resolution.</summary>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    /// <returns><see langword="true"/> when the extension is written.</returns>
    internal static bool HasDefaultImageDpi(object owner)
    {
        return Settings(owner).DefaultImageDpi is not null;
    }

    /// <summary>Reads <c>p14:discardImageEditData</c> ({E76CE94A-…}).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void ReadDiscardImageEditData(PptxReadContext context, PptxPartReader reader, object owner)
    {
        ReadElement(
            context,
            reader,
            owner,
            DiscardImageEditDataName,
            (settings, values, text) => settings.DiscardImageEditData = values.TryParseBoolean(text, "p14:discardImageEditData/@val", out bool value) ? value : true);
    }

    /// <summary>Writes <c>p14:discardImageEditData</c>.</summary>
    /// <param name="writer">The writer, inside the <c>p:ext</c> element.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void WriteDiscardImageEditData(PptxXmlWriter writer, object owner)
    {
        writer.StartElement(Prefix, DiscardImageEditDataName, s_valOrder);
        writer.WriteBoolean("val", Settings(owner).DiscardImageEditData ?? false);
        writer.EndElement();
    }

    /// <summary>Tells whether the presentation declares whether edit data is discarded.</summary>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    /// <returns><see langword="true"/> when the extension is written.</returns>
    internal static bool HasDiscardImageEditData(object owner)
    {
        return Settings(owner).DiscardImageEditData is not null;
    }

    private static PresentationSettings Settings(object owner)
    {
        return ((Presentation)owner).Settings;
    }

    // Reads the extension as raw XML, not through the processed view: the markup-compatibility reader reports an element of a namespace that the part neither understands
    // nor declares ignorable (PS0653) when it moves to one, and p14 is neither, although PowerPoint writes it. The first element of the name among the children of p:ext
    // counts; its val attribute goes to the function with the value reader, which decodes it and reports a fault as the reader of the processed view does.
    internal static void ReadElement(
        PptxReadContext context, PptxPartReader reader, object owner, string name, Action<PresentationSettings, PptxValueReader, string?> read, string namespaceUri = P14)
    {
        var values = new PptxValueReader(context, reader);
        string raw = reader.ReadRawElement(out _);
        string? text = null;
        bool found = false;
        try
        {
            using var source = new StringReader(raw);
            using var xml = XmlReader.Create(source, s_rawSettings);
            while (!found && xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element
                    && xml.Depth == 1
                    && string.Equals(xml.NamespaceURI, namespaceUri, StringComparison.Ordinal)
                    && string.Equals(xml.LocalName, name, StringComparison.Ordinal))
                {
                    found = true;
                    text = xml.GetAttribute("val");
                }
            }
        }
        catch (XmlException)
        {
            // A prefix that an ancestor of the extension declared is the only way to make the parser fail; the extension then declares nothing.
            return;
        }

        if (found)
        {
            read(Settings(owner), values, text);
        }
    }
}
