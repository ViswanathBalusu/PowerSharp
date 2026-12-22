// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml;

namespace PowerSharp.Resources;

/// <summary>Opens the XML parts that are embedded in this assembly: the built-in themes and the parts of the default template.</summary>
internal static class EmbeddedXml
{
    /// <summary>
    /// Opens a part without the comments and the indentation of the source file, which would otherwise be kept as unknown content and saved with every new presentation.
    /// </summary>
    /// <param name="resourceName">The logical name of the resource.</param>
    /// <returns>The part in UTF-8, at its start.</returns>
    /// <exception cref="InvalidOperationException">The resource is missing, which is a defect of the build.</exception>
    public static MemoryStream Open(string resourceName)
    {
        using Stream resource = typeof(EmbeddedXml).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("The embedded resource " + resourceName + " is missing.");
        var part = new MemoryStream();
        using (var reader = XmlReader.Create(resource, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        using (var writer = XmlWriter.Create(part, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) }))
        {
            writer.WriteNode(reader, defattr: false);
        }

        part.Position = 0;
        return part;
    }
}
