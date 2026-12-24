// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Stores the custom XML parts and the tags of a presentation as files of the package below <c>PowerSharp/</c> (T23.19.02, FR-ODP-412): ODF has a place for neither.
/// Other programs leave the files alone or drop them; <see cref="PowerSharpPartsReader"/> reads them back.
/// </summary>
/// <remarks>
/// <c>PowerSharp/data.xml</c> lists the custom XML parts, whose content is in files of their own, and the tags with their owner: the presentation, a slide by its
/// position (from 1), a shape by its <c>ps:shape-id</c> on a slide, or a page that belongs to a slide by that slide and <c>ps:part</c>: its layout, the master of the layout, or its
/// notes. A layout or master is listed with the first slide that shows it. The tags of the shapes of such pages, and of layouts that no slide has, are not stored; they are reported.
/// </remarks>
internal static class PowerSharpPartsWriter
{
    /// <summary>The folder of the files.</summary>
    internal const string Folder = "PowerSharp/";

    /// <summary>The path of the list.</summary>
    internal const string DataPath = Folder + "data.xml";

    private static readonly SafeXmlWriterOptions s_options = new();

    /// <summary>Writes the files.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The slides that are written, in their order.</param>
    /// <param name="addFile">Receives the path, the media type and the content of each file.</param>
    /// <param name="scope">The operation.</param>
    public static void Write(Presentation presentation, IReadOnlyList<Slide> slides, Action<string, string, IBlobSource> addFile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(addFile);
        ArgumentNullException.ThrowIfNull(scope);
        if (presentation.CustomXmlParts.Count == 0 && !HasOwner(presentation, slides))
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (XmlWriter xml = SafeXml.CreateWriter(buffer, s_options))
        {
            string prefix = OdfNamespaces.PrefixOf(OdfNamespace.PowerSharp)!;
            xml.WriteStartElement(prefix, "data", OdfNamespaces.PowerSharpUri);
            int number = 0;
            foreach (CustomXmlPart part in presentation.CustomXmlParts)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                string path = Folder + "customXml/item" + (++number).ToString(CultureInfo.InvariantCulture) + ".xml";
                addFile(path, "text/xml", presentation.Blobs.Get(part.Blob));
                Start(xml, "custom-xml");
                Attribute(xml, "id", part.ItemId.ToString("B", CultureInfo.InvariantCulture));
                Attribute(xml, "path", path);
                foreach (string reference in part.SchemaReferences)
                {
                    Start(xml, "schema");
                    Attribute(xml, "uri", OdfMetaWriter.XmlSafe(reference));
                    xml.WriteEndElement();
                }

                xml.WriteEndElement();
            }

            WriteOwner(xml, presentation.ExistingCustomData, 0, 0);
            var seen = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < slides.Count; i++)
            {
                WriteOwner(xml, slides[i].ExistingCustomData, i + 1, 0);
                foreach ((SlideBase page, string part) in PagesOf(slides[i]))
                {
                    if (seen.Add(page))
                    {
                        WriteOwner(xml, page.ExistingCustomData, i + 1, 0, part);
                    }
                }

                foreach (Shape shape in slides[i].Shapes.Descendants())
                {
                    WriteOwner(xml, IsStored(shape) ? shape.ExistingCustomData : null, i + 1, shape.Id);
                }
            }

            xml.WriteEndElement();
        }

        addFile(DataPath, "text/xml", new OdfMemoryBlob(buffer.ToArray()));
    }

    /// <summary>Tells whether the tags of a shape of a slide are stored: those of one that is written as a declaration are not.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool IsStored(Shape shape)
    {
        return !OdfShapeWriter.IsDeclared(shape);
    }

    /// <summary>Tells whether the tags of a page are stored: those of a layout or master that no slide shows are not.</summary>
    /// <param name="page">The page.</param>
    /// <param name="slides">The slides that are written.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool IsStored(SlideBase page, IReadOnlyList<Slide> slides)
    {
        if (page is Slide)
        {
            return true;
        }

        foreach (Slide slide in slides)
        {
            foreach ((SlideBase known, _) in PagesOf(slide))
            {
                if (known == page)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Gives the pages that are known by a slide, with the name of what they are for it.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The pages.</returns>
    internal static IEnumerable<(SlideBase Page, string Part)> PagesOf(Slide slide)
    {
        if (slide.Layout is { } layout)
        {
            yield return (layout, "layout");
            if (layout.Master is { } master)
            {
                yield return (master, "master");
            }
        }

        if (slide.Notes is { } notes)
        {
            yield return (notes, "notes");
        }
    }

    private static bool HasOwner(Presentation presentation, IReadOnlyList<Slide> slides)
    {
        if (presentation.ExistingCustomData is { IsEmpty: false })
        {
            return true;
        }

        foreach (Slide slide in slides)
        {
            if (slide.ExistingCustomData is { IsEmpty: false })
            {
                return true;
            }

            foreach ((SlideBase page, _) in PagesOf(slide))
            {
                if (page.ExistingCustomData is { IsEmpty: false })
                {
                    return true;
                }
            }

            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape.ExistingCustomData is { IsEmpty: false } && IsStored(shape))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void WriteOwner(XmlWriter xml, CustomData? data, int page, uint shape, string? part = null)
    {
        if (data is not { IsEmpty: false })
        {
            return;
        }

        Start(xml, "owner");
        if (page > 0)
        {
            Attribute(xml, "page", page.ToString(CultureInfo.InvariantCulture));
        }

        if (part is not null)
        {
            Attribute(xml, "part", part);
        }

        if (shape > 0)
        {
            Attribute(xml, "shape-id", shape.ToString(CultureInfo.InvariantCulture));
        }

        foreach (Tag tag in data.Tags)
        {
            Start(xml, "tag");
            Attribute(xml, "name", OdfMetaWriter.XmlSafe(tag.Name));
            Attribute(xml, "value", OdfMetaWriter.XmlSafe(tag.Value));
            xml.WriteEndElement();
        }

        foreach (CustomXmlPart item in data.Parts)
        {
            Start(xml, "part");
            Attribute(xml, "id", item.ItemId.ToString("B", CultureInfo.InvariantCulture));
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static void Start(XmlWriter xml, string localName)
    {
        MasterPageWriter.Start(xml, OdfNamespace.PowerSharp, localName);
    }

    private static void Attribute(XmlWriter xml, string localName, string value)
    {
        MasterPageWriter.Attribute(xml, OdfNamespace.PowerSharp, localName, value);
    }
}
