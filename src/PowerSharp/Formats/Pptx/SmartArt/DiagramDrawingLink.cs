// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>The relationship of the page that a data part names as its drawing (<c>dsp:dataModelExt/@relId</c>, [MS-ODRAWXML]), in the bytes of the part.</summary>
internal static class DiagramDrawingLink
{
    /// <summary>Finds the relationship.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="content">The data part.</param>
    /// <param name="part">Its name.</param>
    /// <returns>The identifier, or <see langword="null"/> when the part names none or is damaged.</returns>
    public static string? Find(OperationScope scope, Stream content, PartName part)
    {
        try
        {
            using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Value);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && string.Equals(reader.LocalName, "dataModelExt", StringComparison.Ordinal))
                {
                    return reader.GetAttribute("relId");
                }
            }
        }
        catch (XmlException)
        {
            // A damaged data part names no drawing.
        }

        return null;
    }

    /// <summary>Names another relationship.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="content">The data part, in which <see cref="Find"/> found a relationship.</param>
    /// <param name="part">Its name.</param>
    /// <param name="relationshipId">The identifier.</param>
    /// <returns>The new bytes.</returns>
    public static byte[] Replace(OperationScope scope, Stream content, PartName part, string relationshipId)
    {
        XDocument document;
        using (XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Value))
        {
            document = XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }

        document.Descendants().First(static element => string.Equals(element.Name.LocalName, "dataModelExt", StringComparison.Ordinal)).SetAttributeValue("relId", relationshipId);
        using var output = new MemoryStream();
        using (XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default))
        {
            document.Save(writer);
        }

        return output.ToArray();
    }
}
