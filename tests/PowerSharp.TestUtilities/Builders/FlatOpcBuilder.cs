// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;

namespace PowerSharp.Testing.Builders;

/// <summary>
/// Builds flat OPC documents, the Office "flat XML" form of a package (namespace
/// <c>http://schemas.microsoft.com/office/2006/xmlPackage</c>, prefix <c>pkg</c>): a <c>pkg:package</c> root whose
/// <c>pkg:part</c> children carry <c>pkg:name</c> and <c>pkg:contentType</c> and either a <c>pkg:xmlData</c> element or
/// base64 <c>pkg:binaryData</c> (FR-TST-320). No standard defines the format, so the output follows the files Office
/// saves. There is no content types stream, and relationships parts are ordinary parts. Parts and relationships are the
/// same model as <see cref="OpcBuilder"/> (<see cref="OpcPart"/>, <see cref="OpcRelationship"/>), so one package
/// description builds both forms; flat-only switches live in <see cref="OpcPart.Flat"/>. Output is deterministic (LF line ends,
/// base64 in lines of 76 characters).
/// </summary>
public sealed class FlatOpcBuilder : OpcPackageBuilder<FlatOpcBuilder>
{
    /// <summary>The flat OPC namespace.</summary>
    public const string PackageNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";

    private const string Prefix = "pkg";
    private const int Base64LineLength = 76;

    /// <summary>Gets or sets the namespace of the root and of all <c>pkg:</c> elements and attributes; <see cref="PackageNamespace"/> by default. Another value builds a document that is not flat OPC.</summary>
    public string NamespaceOverride { get; set; } = PackageNamespace;

    /// <summary>Gets or sets the <c>progid</c> of the <c>mso-application</c> processing instruction (default <c>PowerPoint.Show</c>); <see langword="null"/> writes no instruction.</summary>
    public string? ApplicationProgId { get; set; } = "PowerPoint.Show";

    /// <summary>Gets or sets the local name of the root element (default <c>package</c>).</summary>
    public string RootElementName { get; set; } = "package";

    /// <summary>Builds the document.</summary>
    /// <returns>The bytes of the UTF-8 XML document, without a byte order mark.</returns>
    public byte[] Build()
    {
        List<OpcItem> items = CollectItems();
        return PackageXml.Write("<?xml version=\"1.0\" standalone=\"yes\"?>\n", writer =>
        {
            if (ApplicationProgId is not null)
            {
                writer.WriteProcessingInstruction("mso-application", "progid=\"" + ApplicationProgId + "\"");
                writer.WriteWhitespace("\n");
            }

            writer.WriteStartElement(Prefix, RootElementName, NamespaceOverride);
            foreach (OpcItem item in items)
            {
                if (item.Omitted)
                {
                    continue;
                }

                WritePart(writer, item);
                if (item.DuplicatePart)
                {
                    WritePart(writer, item);
                }
            }

            writer.WriteWhitespace("\n");
            writer.WriteEndElement();
        });
    }

    private static string Base64Lines(byte[] data)
    {
        string base64 = Convert.ToBase64String(data);
        StringBuilder text = new(base64.Length + (base64.Length / Base64LineLength) + 1);
        for (int offset = 0; offset < base64.Length; offset += Base64LineLength)
        {
            if (offset > 0)
            {
                text.Append('\n');
            }

            text.Append(base64, offset, Math.Min(Base64LineLength, base64.Length - offset));
        }

        return text.ToString();
    }

    private void WritePart(XmlWriter writer, OpcItem item)
    {
        FlatPartOptions options = item.Flat;
        writer.WriteWhitespace("\n  ");
        writer.WriteStartElement(Prefix, "part", NamespaceOverride);
        if (!options.OmitName)
        {
            writer.WriteAttributeString(Prefix, "name", NamespaceOverride, item.NameOverride ?? item.PartName);
        }

        if (item.ContentType is not null && item.Registration != OpcContentTypeRegistration.None)
        {
            writer.WriteAttributeString(Prefix, "contentType", NamespaceOverride, item.ContentType);
        }

        if (options.Compression is not null)
        {
            writer.WriteAttributeString(Prefix, "compression", NamespaceOverride, options.Compression);
        }

        if (options.Padding is { } padding)
        {
            writer.WriteAttributeString(Prefix, "padding", NamespaceOverride, padding.ToString(CultureInfo.InvariantCulture));
        }

        if (!options.OmitData)
        {
            bool xml = options.Encoding switch
            {
                FlatPartEncoding.XmlData => true,
                FlatPartEncoding.BinaryData => false,
                _ => item.Text is not null,
            };

            writer.WriteWhitespace("\n    ");
            if (xml)
            {
                writer.WriteStartElement(Prefix, "xmlData", NamespaceOverride);
                WriteXmlContent(writer, item.Text ?? PackageXml.Utf8.GetString(item.Data));
            }
            else
            {
                writer.WriteStartElement(Prefix, "binaryData", NamespaceOverride);
                writer.WriteString(Base64Lines(item.Data));
            }

            writer.WriteEndElement();
        }

        writer.WriteWhitespace("\n  ");
        writer.WriteEndElement();
    }

    private static void WriteXmlContent(XmlWriter writer, string xml)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit };
        using StringReader text = new(xml);
        using var reader = XmlReader.Create(text, settings);
        reader.MoveToContent();
        writer.WriteNode(reader, defattr: true);
    }
}
