// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Objects;

/// <summary>
/// Reads the content of a frame that is neither text nor an image (FR-ODP-255, FR-ODP-256, T23.10.04): a formula becomes math, another document an embedded
/// object with the document as a package of its own, and an OLE object keeps its bytes. Objects are stored, never run or opened.
/// </summary>
internal static class OdfObjectReader
{
    private const string MathNamespace = "http://www.w3.org/1998/Math/MathML";

    /// <summary>Reads the content of a frame, whatever kind of object, medium or table it is.</summary>
    /// <param name="reader">The reader, on the start tag of the content. When the method makes a shape, it ends on the node after the element, else it stays.</param>
    /// <param name="page">The page.</param>
    /// <param name="attributes">The attributes of the frame.</param>
    /// <returns>The detached shape, or <see langword="null"/> when the frame shows its replacement image instead.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static Shape? ReadContent(XmlReader reader, OdfPageContext page, OdfShapeAttributes attributes)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(attributes);
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Table, "table"))
        {
            return OdfTableReader.Read(reader, page, attributes);
        }

        return OdfNamespaces.Identify(reader.NamespaceURI) != OdfNamespace.Draw
            ? null
            : reader.LocalName switch
            {
                "plugin" => OdfMediaReader.Read(reader, page),
                "object" => ReadObject(reader, page),
                "object-ole" => ReadOle(reader, page),
                _ => null,
            };
    }

    private static Shape? ReadObject(XmlReader reader, OdfPageContext page)
    {
        OdfPartContext part = page.Part;
        DiagnosticLocation? location = part.Locate(reader);
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href")?.Trim();
        if (string.IsNullOrEmpty(href))
        {
            return reader.IsEmptyElement ? null : ReadInline(reader, page);
        }

        if (part.Document.Content is not { } content)
        {
            return null;
        }

        if (content.FindSubdocument(href) is not { } document)
        {
            // Not a document of the package: an object that is a file of its own, or a link.
            return ReadFile(reader, page, content, href, location);
        }

        if (document.Kind == OdfSubdocumentKind.Chart)
        {
            ChartFrame? chart = OdfChartReader.Read(document, part.Document, location);
            if (chart is not null)
            {
                Finish(reader);
            }

            return chart;
        }

        if (document.Kind == OdfSubdocumentKind.Formula)
        {
            using XmlReader? math = document.OpenPart("content.xml");
            if (math is not null && TryReadMath(math) is { } item)
            {
                Finish(reader);
                return CreateMathShape(item);
            }
        }

        if (part.Document.DropsObject?.Invoke() == true)
        {
            return null;
        }

        if (document.Pack() is not { } package)
        {
            part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.object:" + href);
            return null;
        }

        part.Document.Losses.Report(DiagnosticDescriptors.EmbeddedDocumentKeptAsEmbeddedObject, location, deduplicationKey: "odf.object:" + document.Path);
        Finish(reader);
        return new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(package, OleDataKind.Unknown)
        {
            ContentType = document.MediaType,
            Extension = document.Extension,
            Home = part.Document.Presentation,
        }));
    }

    private static OleObjectFrame? ReadOle(XmlReader reader, OdfPageContext page)
    {
        string? href = OdfNamespaces.GetAttribute(reader, OdfNamespace.Xlink, "href")?.Trim();
        return string.IsNullOrEmpty(href) || page.Part.Document.Content is not { } content ? null : ReadFile(reader, page, content, href, page.Part.Locate(reader));
    }

    private static OleObjectFrame? ReadFile(XmlReader reader, OdfPageContext page, OdfDocumentContent content, string href, DiagnosticLocation? location)
    {
        Presentation presentation = page.Part.Document.Presentation;
        OleObjectSource source;
        if (content.TryGetFile(href, out BlobId id, out string path))
        {
            if (page.Part.Document.DropsObject?.Invoke() == true)
            {
                return null;
            }

            using Stream bytes = presentation.Blobs.Get(id).OpenRead();
            OleDataKind kind = OleObjectReader.DetectKind(bytes);
            bytes.Position = 0;
            string extension = Path.GetExtension(path).TrimStart('.');
            source = new EmbeddedOle(new OleEmbeddedData(id, kind)
            {
                ProgId = kind == OleDataKind.CompoundFile ? ReadProgId(bytes) : null,
                Extension = extension.Length > 0 ? extension : null,
                Home = presentation,
            });
        }
        else if (OdfDocumentContent.GetExternalTarget(content, href) is { } target)
        {
            source = new LinkedOle(target, UpdateAutomatically: false);
        }
        else
        {
            page.Part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.object:" + href);
            return null;
        }

        Finish(reader);
        return new OleObjectFrame(source) { ProgId = (source as EmbeddedOle)?.Data.ProgId };
    }

    // The programmatic identifier is in the stream that every OLE server writes beside its data; damage leaves the object without one.
    private static string? ReadProgId(Stream content)
    {
        try
        {
            using CompoundFile? file = OleEmbeddedData.TryOpen(content);
            if (file?.Root.GetStream(CompObjStream.Name) is not { } entry)
            {
                return null;
            }

            using Stream stream = entry.OpenRead();
            return CompObjStream.Read(stream)?.ProgId is { Length: > 0 } progId ? progId : null;
        }
        catch (CorruptDocumentException)
        {
            return null;
        }
    }

    // A flat document may hold the formula itself in the element.
    private static AutoShape ReadInline(XmlReader reader, OdfPageContext page)
    {
        OdfPartContext part = page.Part;
        string xml = reader.ReadOuterXml();
        using (XmlReader inner = CreateReader(xml, part))
        {
            if (TryReadMath(inner) is { } item)
            {
                return CreateMathShape(item);
            }
        }

        var shape = new AutoShape();
        using XmlReader kept = CreateReader(xml, part);
        _ = kept.MoveToContent();
        part.Capture.CaptureElement(kept, shape, PreservedAnchor.PartLevel);
        return shape;
    }

    // An element that was read as text is read again under the same rules as the part it comes from.
    internal static XmlReader CreateReader(string xml, OdfPartContext part)
    {
        return OdfXmlReaderFactory.Create(new MemoryStream(Encoding.UTF8.GetBytes(xml)), part.Scope, part.PartName);
    }

    private static MathItem? TryReadMath(XmlReader reader)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "math" && reader.NamespaceURI is MathNamespace)
            {
                string xml = reader.ReadOuterXml();
                if (xml.Length > MathLimits.MaxMathMLLength)
                {
                    return null;
                }

                try
                {
                    return MathItem.FromContent(MathConverter.ParseMathML(xml));
                }
                catch (MathParseException)
                {
                    // The formula stays an embedded object, which loses nothing.
                    return null;
                }
            }
        }

        return null;
    }

    private static AutoShape CreateMathShape(MathItem item)
    {
        var body = new TextBody();
        _ = body.InsertMathParagraph(0, item);
        body.RemoveParagraphAt(1);
        body.Properties.Anchor = TextAnchor.Center;
        body.Properties.Wrap = TextWrapping.None;
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Primitives.Length.Zero;
        body.MarkLayoutClean();
        var shape = new AutoShape { IsTextBox = true };
        ((ITextBodyOwner)shape).SetTextBody(body);
        return shape;
    }

    // LibreOffice writes an empty paragraph into the element, which says nothing.
    private static void Finish(XmlReader reader)
    {
        reader.Skip();
    }
}
