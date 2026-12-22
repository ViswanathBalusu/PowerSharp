// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Reads an extension whose content is in an Office namespace that the part neither understands nor declares ignorable, as PowerPoint writes it.
/// The reader of the part would report that namespace (PS0653) when it moves to the content, so the extension is taken as raw XML and read again
/// by a reader that understands the namespace.
/// </summary>
internal static class OfficeExtensionXml
{
    /// <summary>Takes the extension that a reader is on and opens it on its own.</summary>
    /// <param name="context">The context of the part.</param>
    /// <param name="reader">The reader of the part, on the start tag of the extension; on return it has consumed the extension.</param>
    /// <param name="namespaceUri">The namespace to understand.</param>
    /// <param name="own">The context for the values of the extension: the limits, names and value syntax of the part.</param>
    /// <returns>A reader on the start tag of the extension, which the caller disposes.</returns>
    internal static PptxPartReader Open(PptxReadContext context, PptxPartReader reader, string namespaceUri, out PptxReadContext own)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        string raw = reader.ReadRawElement(out _);
        own = new PptxReadContext(
            context.Scope,
            context.Names,
            PptxUnderstoodNamespaces.MceOptions with { Understood = PptxUnderstoodNamespaces.Default.With(namespaceUri) },
            context.Conformance);
        PptxPartReader content = own.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(raw)), reader.PartName ?? string.Empty, ownsStream: true);
        content.SetOrigin(location, 1);
        _ = content.MoveToContent();
        return content;
    }
}
