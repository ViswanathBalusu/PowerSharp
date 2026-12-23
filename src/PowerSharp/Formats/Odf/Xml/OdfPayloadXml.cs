// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Xml;

/// <summary>Opens preserved ODF elements again, with the same reader and the same limits as the parts they come from.</summary>
internal static class OdfPayloadXml
{
    /// <summary>Opens a preserved element.</summary>
    /// <param name="payload">The payload; its text is one element.</param>
    /// <param name="scope">The scope of the operation.</param>
    /// <returns>A reader on the start tag of the element. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The payload has no text.</exception>
    public static XmlReader Open(PreservedPayload payload, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrEmpty(payload.Text, nameof(payload));

        // The element can use prefixes that an element around it declared.
        var text = new StringBuilder("<w");
        foreach (PreservedNamespace declared in payload.Namespaces)
        {
            _ = text.Append(declared.Prefix.Length == 0 ? " xmlns" : " xmlns:").Append(declared.Prefix).Append("=\"").Append(SecurityElement.Escape(declared.NamespaceUri)).Append('"');
        }

        _ = text.Append('>').Append(payload.Text).Append("</w>");
        XmlReader reader = SafeXml.CreateReader(new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()), writable: false), OdfXmlReaderFactory.Options, scope);
        try
        {
            _ = reader.MoveToContent();
            _ = reader.Read();
            _ = reader.MoveToContent();
            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }
}
