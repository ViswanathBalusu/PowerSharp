// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Defaults;

/// <summary>
/// Makes the content that a new presentation starts with (spec 07 sections 4.17 and 6.12, FR-DOM-320 to FR-DOM-323): the default master with its layouts and theme, or the content of
/// the template of the caller.
/// </summary>
/// <remarks>
/// <para>
/// The default parts are embedded PresentationML. They are put into a flat XML package in memory once, and every call loads that package with the PPTX reader, as if it were a file. The package is
/// then let go, so a presentation made from it is saved like any other new one. The text styles are not in these parts: <see cref="DefaultTextStyles"/> gives them.
/// </para>
/// <para>
/// A template of the caller stays the source of its presentation, because the model does not hold everything that a package can (charts, for example): what is not edited is copied from
/// it. It is read into memory, so the caller's stream can be closed.
/// </para>
/// </remarks>
internal static class DefaultTemplate
{
    /// <summary>The number of layouts of the default master (spec 07 section 6.12).</summary>
    internal const int LayoutCount = 11;

    private const string ResourcePrefix = "PowerSharp.DefaultTemplate.";
    private const string PackageNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string RelationshipTypePrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string PresentationMlType = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string DrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const long DefaultNotesWidth = 6_858_000;
    private const long DefaultNotesHeight = 9_144_000;

    private static readonly Lazy<byte[]> s_package = new(BuildPackage, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Makes a presentation with the default content or with that of <see cref="CreateOptions.Template"/>. It has no source format and no load report.</summary>
    /// <param name="options">The validated options.</param>
    /// <returns>The presentation; the caller sets its properties.</returns>
    public static Presentation Create(CreateOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var load = new LoadOptions
        {
            IdSeed = DeterministicIds.ForCreate(options).Seed,
            TimeProvider = options.TimeProvider,
            Charts = options.Charts,
            SourceAccess = SourceAccess.LoadIntoMemory,
        };
        Presentation presentation;
        if (options.Template is { } template)
        {
            // Any format of the family is a template, so the one the file has is no mismatch. The warnings about it are for the caller; there is nothing to say about the default parts.
            DiagnosticsOptions diagnostics = options.Diagnostics with { Suppressed = options.Diagnostics.Suppressed.Append(DiagnosticDescriptors.VariantMismatch.Code).ToFrozenSet() };
            presentation = PptxPresentationLoader.Load(template, DocumentFormat.Pptx, load with { Diagnostics = diagnostics });
            if (!options.KeepSlides)
            {
                DropSlides(presentation);
            }
        }
        else
        {
            using var package = new MemoryStream(s_package.Value, writable: false);
            presentation = PptxPresentationLoader.Load(package, DocumentFormat.Pptx, load);
            presentation.DetachSourcePackage();
            DefaultTextStyles.ApplyTo(presentation.Masters[0]);
            // What the load of the built-in parts reported is about no file of the caller.
            presentation.SetLoadDiagnostics(DiagnosticSummary.Empty);
            if (options.PromptTexts is { } prompts)
            {
                ApplyPrompts(presentation.Masters[0], prompts);
            }
        }

        presentation.MarkCreated();
        return presentation;
    }

    /// <summary>Opens an embedded part of the default template.</summary>
    /// <param name="name">The file name of the part, such as <c>slideMaster1.xml</c>.</param>
    /// <returns>The part.</returns>
    internal static Stream OpenResource(string name)
    {
        return EmbeddedXml.Open(ResourcePrefix + name);
    }

    private static void DropSlides(Presentation presentation)
    {
        // What refers to the slides goes first.
        presentation.CustomShows.DetachAll();
        presentation.Sections.Clear();
        for (int i = presentation.Slides.Count - 1; i >= 0; i--)
        {
            _ = presentation.Slides.DetachAt(i);
        }
    }

    // ---- prompts ------------------------------------------------------------------------------------------------------------------------------------------------------

    private static void ApplyPrompts(SlideMaster master, PlaceholderPromptTexts prompts)
    {
        foreach (Shape shape in master.Shapes.Shapes)
        {
            if (shape.Placeholder is not { } placeholder)
            {
                continue;
            }

            if (placeholder.Type == PlaceholderType.Title)
            {
                SetText(shape, 0, prompts.MasterTitle);
            }
            else if (placeholder.Type == PlaceholderType.Body)
            {
                for (int level = 0; level < prompts.MasterTextLevels.Count; level++)
                {
                    SetText(shape, level, prompts.MasterTextLevels[level]);
                }
            }
        }

        foreach (SlideLayout layout in master.Layouts)
        {
            ApplyPrompts(layout, prompts);
        }
    }

    /// <summary>Replaces the prompts of the placeholders of a layout of the default template (FR-DOM-323).</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="prompts">The prompts.</param>
    internal static void ApplyPrompts(SlideLayout layout, PlaceholderPromptTexts prompts)
    {
        foreach (Shape shape in layout.Shapes.Shapes)
        {
            SetText(shape, 0, shape.Placeholder?.Type switch
            {
                PlaceholderType.Title or PlaceholderType.CenteredTitle => prompts.Title,
                PlaceholderType.Subtitle => prompts.Subtitle,
                PlaceholderType.Body => prompts.Text,
                PlaceholderType.Object => prompts.Content,
                PlaceholderType.Picture => prompts.Picture,
                _ => null,
            });
        }
    }

    private static void SetText(Shape shape, int paragraph, string? text)
    {
        if (text is not null && shape is ITextBodyOwner { TextBody: { } body } && paragraph < body.Paragraphs.Count && body.Paragraphs[paragraph].Runs.FirstOrDefault() is { } run)
        {
            run.Text = text;
        }
    }

    // ---- notes and handout masters ------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Gets the notes master of a presentation, giving it the default one when it has none (FR-DOM-065, spec 07 section 6.12): a slide image, the body and the header, date,
    /// footer and slide-number placeholders, the built-in notes style and a theme of its own. Creating a presentation does not call this.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The notes master of the presentation.</returns>
    internal static NotesMaster EnsureNotesMaster(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.NotesMaster is { } existing)
        {
            return existing;
        }

        NotesMaster master = CreateNotesMaster(presentation);
        _ = presentation.SetNotesMaster(master);
        return master;
    }

    /// <summary>Creates the default notes master for a presentation without adding it, which leaves the presentation unchanged.</summary>
    /// <param name="presentation">The presentation, whose notes size the master fits.</param>
    /// <returns>The detached notes master.</returns>
    internal static NotesMaster CreateNotesMaster(Presentation presentation)
    {
        var master = new NotesMaster(presentation);
        ReadNotesPage(presentation, master, PageSchema.NotesMaster, "notesMaster1.xml");
        DefaultTextStyles.ApplyTo(master);
        master.Theme = BuiltInThemes.Default;
        return master;
    }

    /// <summary>
    /// Gets the handout master of a presentation, giving it the default one when it has none (FR-DOM-065, spec 07 section 6.12): the header, date, footer and slide-number
    /// placeholders and a theme of its own. Creating a presentation does not call this.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The handout master of the presentation.</returns>
    internal static HandoutMaster EnsureHandoutMaster(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.HandoutMaster is { } existing)
        {
            return existing;
        }

        var master = new HandoutMaster(presentation);
        ReadNotesPage(presentation, master, PageSchema.HandoutMaster, "handoutMaster1.xml");
        master.Theme = BuiltInThemes.Default;
        _ = presentation.SetHandoutMaster(master);
        return master;
    }

    // The parts are laid out on the default notes page; another notes size of the presentation stretches the frames with it.
    private static void ReadNotesPage(Presentation presentation, SlideBase page, PageSchema schema, string part)
    {
        XDocument document;
        using (Stream resource = OpenResource(part))
        using (var reader = XmlReader.Create(resource, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            document = XDocument.Load(reader);
        }

        Size2D size = presentation.NotesSize;
        ScaleFrames(document, size.Width.Emu, DefaultNotesWidth, size.Height.Emu, DefaultNotesHeight);

        using var content = new MemoryStream();
        document.Save(content);
        content.Position = 0;
        ReadPage(page, schema, content, part);
    }

    /// <summary>Stretches the offsets and extents of a page that was laid out on a page of another size.</summary>
    internal static void ScaleFrames(XDocument document, long width, long designedWidth, long height, long designedHeight)
    {
        XNamespace a = DrawingNamespace;
        foreach (XElement point in document.Descendants(a + "off").Concat(document.Descendants(a + "ext")))
        {
            Scale(point, "x", width, designedWidth);
            Scale(point, "cx", width, designedWidth);
            Scale(point, "y", height, designedHeight);
            Scale(point, "cy", height, designedHeight);
        }
    }

    private static void Scale(XElement element, string name, long actual, long designed)
    {
        if (element.Attribute(name) is { } attribute)
        {
            attribute.Value = (long.Parse(attribute.Value, CultureInfo.InvariantCulture) * actual / designed).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Reads an embedded page into a page of the model that has no shapes yet, with the PPTX reader (FR-DOM-321).</summary>
    /// <param name="page">The page.</param>
    /// <param name="schema">The kind of its root.</param>
    /// <param name="content">The PresentationML of the page.</param>
    /// <param name="name">The name that a diagnostic would give the part.</param>
    internal static void ReadPage(SlideBase page, PageSchema schema, Stream content, string name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(content, name);
        // Without the readers of a page the shapes keep their preserved XML only. No part here refers to another, so the targets are those of a write.
        var shapes = PageShapeReaders.CreateForWrite();
        var options = new PageReadOptions { ShapeSeams = shapes.Seams, BlipHost = shapes.Blips };
        _ = CommonSlideDataMapper.Read(context, reader, page, schema, static _ => { }, options);
        shapes.Complete(page);
    }

    // ---- the package --------------------------------------------------------------------------------------------------------------------------------------------------

    private static byte[] BuildPackage()
    {
        int[] layouts = [.. Enumerable.Range(1, LayoutCount)];
        using var stream = new MemoryStream();
        using (var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) }))
        {
            xml.WriteStartElement("pkg", "package", PackageNamespace);
            WriteRelationships(xml, "/_rels/.rels", [("officeDocument", "ppt/presentation.xml")]);
            WritePart(xml, "/ppt/presentation.xml", PresentationMlType + "presentation.main+xml", OpenResource("presentation.xml"));
            WriteRelationships(xml, "/ppt/_rels/presentation.xml.rels", [("slideMaster", "slideMasters/slideMaster1.xml")]);
            WritePart(xml, "/ppt/slideMasters/slideMaster1.xml", PresentationMlType + "slideMaster+xml", OpenResource("slideMaster1.xml"));

            // The master names layout n as rId n.
            WriteRelationships(xml, "/ppt/slideMasters/_rels/slideMaster1.xml.rels", [.. layouts.Select(static n => ("slideLayout", "../slideLayouts/" + LayoutName(n))), ("theme", "../theme/theme1.xml")]);
            foreach (string name in layouts.Select(LayoutName))
            {
                WritePart(xml, "/ppt/slideLayouts/" + name, PresentationMlType + "slideLayout+xml", OpenResource(name));
                WriteRelationships(xml, "/ppt/slideLayouts/_rels/" + name + ".rels", [("slideMaster", "../slideMasters/slideMaster1.xml")]);
            }

            WritePart(xml, "/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml", BuiltInThemes.OpenResource(BuiltInThemes.DefaultName));
            xml.WriteEndElement();
        }

        return stream.ToArray();
    }

    private static string LayoutName(int number)
    {
        return string.Create(CultureInfo.InvariantCulture, $"slideLayout{number}.xml");
    }

    private static void WritePart(XmlWriter xml, string name, string contentType, Stream content)
    {
        using (content)
        using (var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            _ = reader.MoveToContent();
            StartPart(xml, name, contentType);
            xml.WriteNode(reader, defattr: false);
            EndPart(xml);
        }
    }

    private static void WriteRelationships(XmlWriter xml, string name, IReadOnlyList<(string Type, string Target)> relationships)
    {
        StartPart(xml, name, "application/vnd.openxmlformats-package.relationships+xml");
        xml.WriteStartElement("Relationships", RelationshipsNamespace);
        for (int i = 0; i < relationships.Count; i++)
        {
            xml.WriteStartElement("Relationship", RelationshipsNamespace);
            xml.WriteAttributeString("Id", string.Create(CultureInfo.InvariantCulture, $"rId{i + 1}"));
            xml.WriteAttributeString("Type", RelationshipTypePrefix + relationships[i].Type);
            xml.WriteAttributeString("Target", relationships[i].Target);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        EndPart(xml);
    }

    private static void StartPart(XmlWriter xml, string name, string contentType)
    {
        xml.WriteStartElement("part", PackageNamespace);
        xml.WriteAttributeString("name", PackageNamespace, name);
        xml.WriteAttributeString("contentType", PackageNamespace, contentType);
        xml.WriteStartElement("xmlData", PackageNamespace);
    }

    private static void EndPart(XmlWriter xml)
    {
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
