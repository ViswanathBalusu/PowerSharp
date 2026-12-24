// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the round-trip records: the theme, the color map, the text styles with nine levels, the layout, the defaults of headers and footers, the table styles and the timing
/// (FR-PPT-316, FR-PPT-320, FR-PPT-327, FR-PPT-332).
/// </summary>
/// <remarks>
/// A payload is a small Open Packaging package with the part and relationship names that PowerPoint 16.0 uses (measured), or for the color map one XML element. The binary records say
/// the same as far as the format can, so a reader that skips these records loses only what the format lacks. A payload of the file that was read stays as it was while the model
/// still says the same (<see cref="RoundTripKeeper"/>).
/// </remarks>
internal static class RoundTripWriter
{
    private const string RelationshipBase = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string MicrosoftRelationshipBase = "http://schemas.microsoft.com/office/2006/relationships/";
    private const string ContentTypeBase = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const uint ShapesPerCluster = 1024;

    /// <summary>Writes the theme of a master as <c>RoundTripTheme12Atom</c>.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="page">The master, or the layout of a content master.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteTheme(RecordWriter writer, Theme theme, SlideBase page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlyMemory<byte> content = context.Keeper.Choose(page, RecordType.RoundTripTheme12Atom, Save(theme), (payloads, records, empty) =>
        {
            SlideMaster master = empty.Masters[0];
            if (!RoundTripThemeReader.ReadTheme(payloads, records, master))
            {
                return null;
            }

            // PowerPoint puts the number of the layout before the name of the theme in a content master.
            if (page is SlideLayout && master.Theme.Name is { } read && theme.Name is { } known && read.EndsWith("_" + known, StringComparison.Ordinal))
            {
                // A new name takes the family away.
                ThemeFamily? family = master.Theme.Family;
                master.Theme.Name = known;
                master.Theme.Family = family;
            }

            return Save(master.Theme);
        });
        Write(writer, RecordType.RoundTripTheme12Atom, content);

        static ReadOnlyMemory<byte> Save(Theme theme)
        {
            using var content = new MemoryStream();
            ThemeFile.Save(theme, content);
            return content.ToArray();
        }
    }

    /// <summary>Writes the color map of a master as <c>RoundTripColorMapping12Atom</c>.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="map">The color map.</param>
    /// <param name="page">The master.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteColorMap(RecordWriter writer, ColorMap map, SlideBase page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlyMemory<byte> content = context.Keeper.Choose(
            page,
            RecordType.RoundTripColorMapping12Atom,
            Save(map, context.Scope),
            (payloads, records, _) => RoundTripThemeReader.ReadColorMap(payloads, records) is { } read ? Save(read, context.Scope) : null);
        Write(writer, RecordType.RoundTripColorMapping12Atom, content);

        static ReadOnlyMemory<byte> Save(ColorMap map, OperationScope scope)
        {
            return WriteXml(scope, "clrMap", new NamespaceOrder("a", ThemeXml.DrawingMlNamespace), xml => ColorMapMapper.WriteAttributes(xml, map));
        }
    }

    /// <summary>Writes the theme override and the color map override of a page that has them.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The slide, the layout or the notes page.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteOverrides(RecordWriter writer, SlideBase page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        (ThemeOverride? theme, ColorMap? map) = page switch
        {
            Slide slide => (slide.ThemeOverride, slide.ColorMapOverride),
            NotesSlide notes => (notes.ThemeOverride, notes.ColorMapOverride),

            // The XML of a layout has its color map.
            SlideLayout layout => (layout.ThemeOverride, null),
            _ => (null, null),
        };
        if (theme is not null)
        {
            ReadOnlyMemory<byte> content = context.Keeper.Choose(
                page,
                RecordType.RoundTripTheme12Atom,
                Save(theme),
                static (payloads, records, empty) => RoundTripThemeReader.ReadOverride(payloads, records, empty) is { } read ? Save(read) : null);
            Write(writer, RecordType.RoundTripTheme12Atom, content);
        }

        if (map is not null)
        {
            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            namespaces.Use("a", ThemeXml.DrawingMlNamespace);
            ReadOnlyMemory<byte> content = WriteXml(context.Scope, "clrMapOvr", namespaces, xml =>
            {
                xml.StartElement("a", "overrideClrMapping");
                ColorMapMapper.WriteAttributes(xml, map);
                xml.EndElement();
            });
            Write(writer, RecordType.RoundTripColorMapping12Atom, content);
        }

        static ReadOnlyMemory<byte> Save(ThemeOverride theme)
        {
            using var content = new MemoryStream();
            ThemeFile.SaveOverride(theme, content);
            return content.ToArray();
        }
    }

    /// <summary>Writes text styles as a package with a part that has <c>p:txStyles</c> as its root.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="type"><c>RoundTripOArtTextStyles12Atom</c>, or <c>RoundTripNotesMasterTextStyles12Atom</c> with the notes style in the place of the body style.</param>
    /// <param name="styles">The styles.</param>
    /// <param name="page">The master.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteTextStyles(RecordWriter writer, RecordType type, MasterTextStyles styles, SlideBase page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(styles);
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlyMemory<byte> content = context.Keeper.Choose(page, type, Save(styles, context.Presentation, context.Scope), (payloads, records, empty) =>
        {
            var read = new MasterTextStyles();
            return (type == RecordType.RoundTripOArtTextStyles12Atom
                ? RoundTripStylesReader.ReadTextStyles(payloads, records, read)
                : RoundTripStylesReader.ReadNotesStyle(payloads, records, read.Body))
                ? Save(read, empty, context.Scope)
                : null;
        });
        Write(writer, type, content);

        static ReadOnlyMemory<byte> Save(MasterTextStyles styles, Presentation presentation, OperationScope scope)
        {
            return CreatePresentationPart("slideMaster", presentation, scope, (output, name, hyperlinks, images) =>
            {
                using var xml = new PptxXmlWriter(output, scope, name);
                var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
                namespaces.Use("a", ThemeXml.DrawingMlNamespace);
                namespaces.Use("r", OoxmlNamespaces.RelationshipsTransitional);
                MasterTextStylesMapper.Write(xml, styles, null, hyperlinks, images, namespaces);
                xml.Complete();
            });
        }
    }

    /// <summary>
    /// Writes a layout as <c>RoundTripContentMasterInfo12Atom</c>, without the placeholders that the content master draws itself. The instance has the number of the layout.
    /// </summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The content master.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteLayout(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var layout = (SlideLayout)page.Page;
        ReadOnlyMemory<byte> content = context.Keeper.Choose(
            layout,
            RecordType.RoundTripContentMasterInfo12Atom,
            Save(layout, context.Presentation, context.Scope),
            (payloads, records, empty) =>
            {
                if (records.Find(RecordType.RoundTripContentMasterInfo12Atom) is not { } record || ContentMasterReader.ReadLayout(empty, payloads, records, record) is not { } read)
                {
                    return null;
                }

                _ = empty.PageIds.AssignNewId(read);
                empty.Masters[0].Layouts.AttachLast(read);
                return Save(read, empty, context.Scope);
            });
        Write(writer, RecordType.RoundTripContentMasterInfo12Atom, content, (ushort)Math.Min(page.LayoutNumber, RecordHeader.MaxInstance));

        static ReadOnlyMemory<byte> Save(SlideLayout layout, Presentation presentation, OperationScope scope)
        {
            return CreatePresentationPart("slideLayout", presentation, scope, (output, name, hyperlinks, images) =>
            {
                var shapes = new PageShapeWriters(images, hyperlinks);
                ShapeChildWriter? next = shapes.Seams.Element;
                shapes.Seams.Element = (services, shape) =>
                    (ReferenceEquals(shape.Parent, layout.Shapes) && PlaceholderDrawing.IsDrawnInContentMaster(shape)) || next?.Invoke(services, shape) == true;
                var options = new PageWriteOptions { BlipHost = images, HyperlinkHost = hyperlinks, ShapeTree = shapes.ShapeTree };
                SlideLayoutPartMapper.Write(layout, output, scope, name, options);
            });
        }
    }

    /// <summary>Writes which header and footer items the new pages of a master get, as <c>RoundTripHeaderFooterDefaults12Atom</c>.</summary>
    /// <param name="writer">The writer, in the master.</param>
    /// <param name="flags">The settings, or <see langword="null"/> for a master without any.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal static void WriteHeaderFooterDefaults(RecordWriter writer, HeaderFooterFlags? flags)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (flags is not null)
        {
            writer.WriteAtom(
                (ushort)RecordType.RoundTripHeaderFooterDefaults12Atom, [(byte)((flags.DateTime ? 1 : 0) | (flags.Footer ? 2 : 0) | (flags.Header ? 4 : 0) | (flags.SlideNumber ? 8 : 0))]);
        }
    }

    /// <summary>Writes the table styles as <c>RoundTripCustomTableStyles12Atom</c>. As in the files of PowerPoint, the record is there without own styles too.</summary>
    /// <param name="writer">The writer, in the document.</param>
    /// <param name="context">The save.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void WriteTableStyles(RecordWriter writer, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlyMemory<byte> content = context.Keeper.Choose(
            context.Presentation.Settings,
            RecordType.RoundTripCustomTableStyles12Atom,
            Save(context.Presentation, context.Scope),
            (payloads, records, empty) => RoundTripStylesReader.ReadTableStyles(payloads, records, empty) ? Save(empty, context.Scope) : null);
        Write(writer, RecordType.RoundTripCustomTableStyles12Atom, content);

        static ReadOnlyMemory<byte> Save(Presentation presentation, OperationScope scope)
        {
            return CreatePackage(
                PartName.Parse("/tableStyles.xml"), ContentTypeBase + "tableStyles+xml", RelationshipBase + "tableStyles", presentation, scope, (output, name, _, _) =>
                {
                    using var xml = new PptxXmlWriter(output, scope, name);
                    TableStylesPartWriter.Write(xml, presentation);
                    xml.Complete();
                });
        }
    }

    /// <summary>Writes the timing of a page as <c>RoundTripAnimationAtom12Atom</c>. The XML names a shape by the low bits of its identifier in the file.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    /// <returns><see langword="false"/>, and nothing is written, for a timing without content and for one with a shape that the file does not have.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static bool WriteTiming(RecordWriter writer, SlideTiming timing, SlideBase page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        if ((timing.IsReadOnly ? timing.Loaded?.Element : new TimingWriter().Write(timing)) is not { } source)
        {
            return false;
        }

        XElement element = TimingXml.Copy(source);
        var owners = new Dictionary<uint, Shape>();
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (context.FileShapeIds.TryGetValue(shape, out uint id) && !owners.TryAdd(id % ShapesPerCluster, shape))
            {
                return false;
            }
        }

        foreach (XAttribute attribute in element.Descendants().Attributes(TimingXml.ShapeId))
        {
            if (!uint.TryParse(attribute.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number)
                || page.Shapes.FindById(number) is not { } shape
                || !context.FileShapeIds.TryGetValue(shape, out uint id))
            {
                return false;
            }

            attribute.Value = (id % ShapesPerCluster).ToString(CultureInfo.InvariantCulture);
        }

        ReadOnlyMemory<byte> content = CreatePackage(
            PartName.Parse("/drs/timingInfo.xml"), "application/vnd.ms-office.DrsTimingInfo+xml", MicrosoftRelationshipBase + "timingInfo", context.Presentation, context.Scope, (output, name, _, _, part) =>
            {
                using var xml = new PptxXmlWriter(output, context.Scope, name);
                TimingWriter.Finish(element, xml, sound => AddSound(part, context.Presentation, sound));
                element.WriteTo(xml.Writer);
            });
        Write(writer, RecordType.RoundTripAnimationAtom12Atom, content);
        return true;
    }

    /// <summary>Creates a package with one main part, the pictures that it uses and what else its writer adds.</summary>
    /// <param name="name">The name of the main part.</param>
    /// <param name="contentType">The content type of the main part.</param>
    /// <param name="relationship">The type of the relationship that leads to the main part.</param>
    /// <param name="presentation">Has the pictures.</param>
    /// <param name="scope">The save.</param>
    /// <param name="write">Writes the main part.</param>
    /// <returns>The bytes of the package, which are the same for the same content.</returns>
    internal static ReadOnlyMemory<byte> CreatePackage(
        PartName name, string contentType, string relationship, Presentation presentation, OperationScope scope, Action<Stream, string, RelationshipHyperlinkHost, RelationshipBlipWriteHost> write)
    {
        return CreatePackage(name, contentType, relationship, presentation, scope, (output, part, hyperlinks, images, _) => write(output, part, hyperlinks, images));
    }

    private static ReadOnlyMemory<byte> CreatePackage(
        PartName name,
        string contentType,
        string relationship,
        Presentation presentation,
        OperationScope scope,
        Action<Stream, string, RelationshipHyperlinkHost, RelationshipBlipWriteHost, (OpcPackage Package, OpcPart Part)> write)
    {
        using var package = OpcPackage.Create();
        OpcPart part = package.AddPart(name, contentType);
        var pictures = new ImagePartWriter(presentation, new PartNameAllocator(), ImageDeduplication.Full, scope.Diagnostics);
        RelationshipBlipWriteHost images = pictures.CreateHost(part.Relationships);
        var sounds = new Dictionary<HyperlinkSound, PartName>();
        using (Stream output = part.OpenWrite())
        {
            var bindings = new HyperlinkPartBindings { AddAudio = sound => AddSoundPart(package, sounds, sound) };
            write(output, name.Value, new RelationshipHyperlinkHost(part.Relationships, bindings), images, (package, part));
        }

        foreach (PartPlanEntry entry in pictures.Entries)
        {
            if (pictures.TryGetContent(entry.Part.Name, out IBlobSource? source))
            {
                using Stream output = package.AddPart(entry.Part.Name, entry.Part.ContentType).OpenWrite();
                using Stream input = source.OpenRead();
                input.CopyTo(output);
            }
        }

        _ = package.Relationships.AddInternal(relationship, name, "rId1");
        using var content = new MemoryStream();

        // The package reports progress of its own, which must not count as progress of the save.
        using (OperationScope nested = scope.BeginNested())
        {
            package.Save(content, new PackageWriteOptions(), null, nested);
        }

        return content.ToArray();
    }

    private static ReadOnlyMemory<byte> CreatePresentationPart(
        string kind, Presentation presentation, OperationScope scope, Action<Stream, string, RelationshipHyperlinkHost, RelationshipBlipWriteHost> write)
    {
        return CreatePackage(PartName.Parse("/drs/" + kind + "s/" + kind + "1.xml"), ContentTypeBase + kind + "+xml", RelationshipBase + kind, presentation, scope, write);
    }

    private static PartName AddSoundPart(OpcPackage package, Dictionary<HyperlinkSound, PartName> sounds, HyperlinkSound sound)
    {
        if (!sounds.TryGetValue(sound, out PartName name))
        {
            name = PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/drs/media/audio{sounds.Count + 1}.wav"));
            using Stream output = package.AddPart(name, "audio/wav").OpenWrite();
            output.Write(sound.Data.Span);
            sounds.Add(sound, name);
        }

        return name;
    }

    private static string AddSound((OpcPackage Package, OpcPart Part) target, Presentation presentation, BlobId sound)
    {
        var name = PartName.Parse("/drs/media/" + sound.ToString() + ".wav");
        if (target.Package.GetPart(name) is null)
        {
            using Stream output = target.Package.AddPart(name, "audio/wav").OpenWrite();
            using Stream input = presentation.Blobs.Get(sound).OpenRead();
            input.CopyTo(output);
        }

        foreach (Relationship known in target.Part.Relationships)
        {
            if (known.ResolvedTarget == name)
            {
                return known.Id;
            }
        }

        return target.Part.Relationships.AddInternal(RelationshipBase + "audio", name).Id;
    }

    private static ReadOnlyMemory<byte> WriteXml(OperationScope scope, string root, NamespaceOrder namespaces, Action<PptxXmlWriter> write)
    {
        using var content = new MemoryStream();
        using (var xml = new PptxXmlWriter(content, scope, root))
        {
            xml.StartRoot(root, namespaces);
            write(xml);
            xml.EndElement();
            xml.Complete();
        }

        return content.ToArray();
    }

    private static void Write(RecordWriter writer, RecordType type, ReadOnlyMemory<byte> content, ushort instance = 0)
    {
        writer.WriteAtom((ushort)type, content.Span, instance: instance);
    }
}
