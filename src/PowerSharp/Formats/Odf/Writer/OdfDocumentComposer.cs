// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Settings;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Makes the parts and files of an OpenDocument presentation from a presentation (spec 23 section 6.8, FR-ODP-370 to FR-ODP-394). Everything is made before the first
/// byte of the document is written, so that what is lost is known then (FR-ODP-400).
/// </summary>
/// <remarks>
/// <para>
/// <b>Masters.</b> Each pair of a master and a layout that a slide uses is a master page. A template, and a presentation without slides, keeps the layouts that no slide
/// uses too, because they are what it is for; they are left out and reported otherwise.
/// </para>
/// <para>The presentation is only read. An object belongs to one save and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfDocumentComposer
{
    // The automatic styles of the two parts share one scope in a flat document, so their names must differ.
    private const string MasterStylePrefix = "M";

    private readonly Presentation _presentation;
    private readonly DocumentProperties _properties;
    private readonly OdpSaveOptions _options;
    private readonly OdfSaveLosses _losses;
    private readonly OperationScope _scope;
    private readonly IReadOnlyList<Slide> _slides;
    private readonly OdfTargetProfile _profile;
    private readonly List<OutputFile> _files = [];
    // As the writers of the package compare them, with the paths that belong to the parts.
    private readonly HashSet<string> _paths = new(
        [OdfFormatDetection.MimetypeEntryName, OdfFormatDetection.ManifestEntryName, .. Enum.GetValues<OdfRootKind>().Select(OdfXmlPartWriter.PartName)],
        StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _templateNames = new(StringComparer.Ordinal);
    private readonly List<OdfTableWriter> _tables = [];
    private readonly List<OdfThemeResolver> _themes = [];
    private readonly Dictionary<EffectiveTheme, OdfThemeResolver> _byTheme = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Slide, string> _pageNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, (MasterPageEntry Entry, SlideMaster Master)> _masterPages = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideMaster> _mastersWithPlaceholders = new(ReferenceEqualityComparer.Instance);
    private readonly AutomaticStyleTable _masterStyles = new(MasterStylePrefix);
    private readonly AutomaticStyleTable _contentStyles = new();
    private readonly OdfGraphicStyleWriter _graphics;
    private readonly OutlineStyleWriter _outline;
    private readonly OdfShapeWriter _masterShapes;
    private readonly OdfShapeWriter _shapes;
    private readonly SmilTimingWriter _timing;
    private readonly OdfTransitionWriter _transitions;
    private readonly MasterPageWriter _masters;
    private readonly PageWriter _pages;
    private readonly OdfNotesWriter _notes;
    private readonly OdfShapeIds _ids;
    private readonly FontFaceWriter _fonts;
    private readonly OdfThemeResolver _defaultTheme;

    // The files of the round trip need a package; a flat document has no place for them.
    private readonly bool _storesData;
    private SectionMarkerWriter? _sections;

    private OdfDocumentComposer(Presentation presentation, SaveOptions save, OdpSaveOptions options, IReadOnlyList<Slide> slides, OdfSaveLosses losses, OperationScope scope)
    {
        _presentation = presentation;
        _properties = PropertyUpdatePolicy.Prepare(presentation, save);
        _options = options;
        _slides = slides;
        _losses = losses;
        _scope = scope;
        _profile = OdfTargetProfile.From(options);
        _storesData = _profile is { WritesRoundTripMarkers: true, IsFlat: false };
        if (presentation.Masters.Count == 0)
        {
            throw new InvalidOperationException("The presentation has no slide master (INV-DOM-3), so it cannot be saved.");
        }

        SlideBase first = slides.Count > 0 ? slides[0] : presentation.Masters[0];
        _defaultTheme = ThemeOf(first);
        var media = new OdfMediaWriter(options, AddFile, null, scope) { Losses = losses, AddDirectory = _profile.IsFlat ? null : AddDirectory, AddObjectDirectory = AddDirectory };
        _graphics = new OdfGraphicStyleWriter(_profile, reference => presentation.Images.Find(reference.Id), media.AddPicture) { Losses = losses };
        _outline = new OutlineStyleWriter(_defaultTheme, scope) { Losses = losses };
        var services = new OdfShapeServices(presentation, options, _profile, _graphics, media, losses, scope)
        {
            SlideName = slide => _pageNames.GetValueOrDefault(slide),
            Charts = new OdfChartWriter(presentation, _profile, save.Layout.ChartSnapshot, losses, scope),
            SmartArt = save.Layout.SmartArt,
            Ink = save.Layout.InkSnapshot,
        };
        _masterShapes = CreateShapeWriter(services, _masterStyles, "table-master");
        _shapes = CreateShapeWriter(services, _contentStyles, "table-");
        _timing = new SmilTimingWriter(_profile, scope, AddSound) { Losses = losses };
        _transitions = new OdfTransitionWriter(_profile, scope, AddSound) { Losses = losses };
        _ids = new OdfShapeIds(_timing.FindId);
        _masters = new MasterPageWriter(_outline, _masterStyles, _profile, presentation.SlideSize, presentation.NotesSize, scope) { Losses = losses };
        _pages = new PageWriter(_contentStyles, _defaultTheme, _profile, scope) { Losses = losses };
        _notes = new OdfNotesWriter(_masters, _masterStyles, _defaultTheme, _profile, scope);
        _fonts = new FontFaceWriter(options, AddFile, scope) { Losses = losses };

        string? AddSound(BlobId id, string name)
        {
            using Stream stream = presentation.Blobs.Get(id).OpenRead();
            using var content = new MemoryStream();
            stream.CopyTo(content);
            return media.AddSound(HyperlinkSound.FromWav(name.Length > 0 ? name : "sound", content.ToArray()));
        }
    }

    /// <summary>Gets the profile that the parts are written with; it counts what it leaves out.</summary>
    public OdfTargetProfile Profile => _profile;

    /// <summary>Makes the parts of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="save">The options of the save, for what the document properties say.</param>
    /// <param name="options">The options of the format; <see cref="OdpSaveOptions.Flat"/> and <see cref="OdpSaveOptions.Template"/> name the format.</param>
    /// <param name="slides">The slides to write, in the order of the presentation.</param>
    /// <param name="losses">Receives what cannot be written as it is.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The document.</returns>
    public static OdfDocumentComposer Compose(Presentation presentation, SaveOptions save, OdpSaveOptions options, IReadOnlyList<Slide> slides, OdfSaveLosses losses, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(losses);
        ArgumentNullException.ThrowIfNull(scope);
        var composer = new OdfDocumentComposer(presentation, save, options, slides, losses, scope);
        composer.ReportStructure();
        composer.AddMasters();
        composer.AddSlides();
        composer.AddHandout();
        composer.AddRoundTripFiles();
        composer.AddKeptFiles();
        composer._fonts.AddRange(composer._outline.Typefaces);
        foreach (OdfThemeResolver theme in composer._themes)
        {
            if (theme.ThemeValueCount > 0)
            {
                losses.Report(DiagnosticDescriptors.ThemeColorsAndFontsResolved, "theme");
                break;
            }
        }

        return composer;
    }

    /// <summary>Writes every part once to nowhere, so that the profile has counted everything that it leaves out.</summary>
    public void Rehearse()
    {
        if (_profile.IsFlat)
        {
            Write(Stream.Null, null);
            return;
        }

        foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
        {
            OdfXmlPartWriter.Write(Stream.Null, kind, _profile.Version, _profile.Filter(write), _scope, declare);
        }
    }

    /// <summary>Writes the document.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="encryptor">Encrypts the entries, or <see langword="null"/> for a plain document. A flat document has no encrypted form.</param>
    public void Write(Stream output, OdfEntryEncryptor? encryptor)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_profile.IsFlat)
        {
            if (encryptor is not null)
            {
                throw new ArgumentException("A flat document cannot be encrypted.", nameof(encryptor));
            }

            var flat = new FlatOdfWriter(_profile, _scope);
            foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
            {
                flat.SetPart(kind, _profile.Filter(write), declare);
            }

            foreach (OutputFile file in _files)
            {
                if (file.Source is { } source)
                {
                    flat.AddFile(file.Path, file.MediaType, source);
                }
                else
                {
                    flat.AddDirectory(file.Path, file.MediaType);
                }
            }

            flat.Write(output);
            return;
        }

        var package = new OdfPackageWriter(_profile.Version, _profile.IsTemplate, _scope);
        foreach ((OdfRootKind kind, Action<XmlWriter> write, IReadOnlyCollection<OdfNamespace>? declare) in Parts())
        {
            package.SetPart(kind, _profile.Filter(write), declare);
        }

        foreach (OutputFile file in _files)
        {
            if (file.Source is { } source)
            {
                package.AddFile(file.Path, file.MediaType, source);
            }
            else
            {
                package.AddDirectory(file.Path, file.MediaType);
            }
        }

        package.SetEncryption(encryptor);
        package.Write(output);
    }

    // Bits 1 to 3 of fsType say what the license permits; an outline may be embedded unless it is restricted or only its bitmaps may be.
    private static bool PermitsEmbedding(IBlobSource? font)
    {
        if (font is null)
        {
            return false;
        }

        using Stream stream = font.OpenRead();
        Span<byte> head = stackalloc byte[12];
        if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length)
        {
            return false;
        }

        int tables = BinaryPrimitives.ReadUInt16BigEndian(head[4..]);
        if (tables > 256 || BinaryPrimitives.ReadUInt32BigEndian(head) is not (0x00010000 or 0x4F54544F or 0x74727565))
        {
            return false;
        }

        byte[] directory = new byte[tables * 16];
        if (stream.ReadAtLeast(directory, directory.Length, throwOnEndOfStream: false) < directory.Length)
        {
            return false;
        }

        for (int i = 0; i < tables; i++)
        {
            ReadOnlySpan<byte> table = directory.AsSpan(i * 16, 16);
            if (BinaryPrimitives.ReadUInt32BigEndian(table) != 0x4F532F32)
            {
                continue;
            }

            long offset = BinaryPrimitives.ReadUInt32BigEndian(table[8..]) + 8L;
            Span<byte> type = stackalloc byte[2];
            using Stream second = font.OpenRead();
            byte[] skipped = new byte[4096];
            while (offset > 0)
            {
                int read = second.Read(skipped, 0, (int)Math.Min(offset, skipped.Length));
                if (read == 0)
                {
                    return false;
                }

                offset -= read;
            }

            if (second.ReadAtLeast(type, 2, throwOnEndOfStream: false) < 2)
            {
                return false;
            }

            int flags = BinaryPrimitives.ReadUInt16BigEndian(type);
            return (flags & 0x000E) != 0x0002 && (flags & 0x0200) == 0;
        }

        return false;
    }

    private static void Start(XmlWriter xml, OdfNamespace ns, string localName)
    {
        MasterPageWriter.Start(xml, ns, localName);
    }

    private static void Section(XmlWriter xml, string localName, params ReadOnlySpan<Action<XmlWriter>> writers)
    {
        Start(xml, OdfNamespace.Office, localName);
        foreach (Action<XmlWriter> write in writers)
        {
            write(xml);
        }

        xml.WriteEndElement();
    }

    private static bool IsPlain(Shape shape)
    {
        return shape.Placeholder is null;
    }

    private OdfShapeWriter CreateShapeWriter(OdfShapeServices services, AutomaticStyleTable styles, string templatePrefix)
    {
        var text = new OdfTextWriter(_outline, styles, _scope) { Losses = _losses };
        return new OdfShapeWriter(services, styles, text, _outline, theme =>
        {
            var table = new OdfTableWriter(styles, text, theme, _options, _scope, templatePrefix + (_tables.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "-", _templateNames) { Losses = _losses };
            _tables.Add(table);
            return table;
        });
    }

    private void AddFile(string path, string mediaType, IBlobSource source)
    {
        if (_paths.Add(path))
        {
            _files.Add(new OutputFile(path, mediaType, source));
        }
    }

    private void AddDirectory(string path, string mediaType)
    {
        if (_paths.Add(path))
        {
            _files.Add(new OutputFile(path, mediaType, null));
        }
    }

    private OdfThemeResolver ThemeOf(SlideBase page)
    {
        EffectiveTheme theme = page.GetEffectiveTheme();
        if (!_byTheme.TryGetValue(theme, out OdfThemeResolver? resolver))
        {
            resolver = new OdfThemeResolver(theme, font => theme.ResolveTypeface(font, null), null);
            _byTheme.Add(theme, resolver);
            _themes.Add(resolver);
        }

        return resolver;
    }

    // ---- What a document of this format has no place for ----

    private void ReportStructure()
    {
        if (_profile.WritesRoundTripMarkers)
        {
            _sections = SectionMarkerWriter.Create(_presentation.SectionsOrNull, _slides);
        }

        for (int i = _sections is null ? _presentation.SectionsOrNull?.Count ?? 0 : 0; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.SectionsDropped2);
        }

        for (int i = _storesData ? 0 : _presentation.CustomXmlParts.Count; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.CustomXMLDropped);
        }

        if (_presentation.VbaProject is not null)
        {
            _losses.Report(DiagnosticDescriptors.VBAProjectDropped);
        }

        foreach (EmbeddedFont font in _presentation.FontsForReading.EmbeddedFonts)
        {
            _fonts.Add(new OdfFontSource(font.Typeface, font.PitchFamily, font.Panose, font.Charset, font.Regular ?? font.Bold ?? font.Italic ?? font.BoldItalic, PermitsEmbedding(font.Regular)));
            if (_options.EmbedFonts && (font.Bold ?? font.Italic ?? font.BoldItalic) is not null)
            {
                _losses.Report(DiagnosticDescriptors.EmbeddedFontDropped2, "font.embeddedStyles");
            }
        }

        if (_presentation.ExistingSecurity is { } security)
        {
            if (security.SensitivityLabels.Count > 0)
            {
                _ = BinaryLabelMapper.PrepareSave(security, _properties.Custom);
                _losses.Report(DiagnosticDescriptors.SensitivityLabelsKeptAsCustomProperties);
            }

            if (security.WriteProtection is not null)
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, "security.writeProtection");
            }
        }

        if (_presentation.SourcePackage is { } package && SignatureSaveStage.IsSigned(package.Package))
        {
            _losses.Report(DiagnosticDescriptors.OOXMLSignaturesDropped, "signature");
        }

        if (_presentation.OdfSource is { SignatureFiles: > 0 } && _presentation.ExistingSecurity?.Signatures.LeavesFileSignatures != false)
        {
            _losses.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, "odf.signature");
        }

        ReportTags(_storesData ? null : _presentation.ExistingCustomData);
    }

    private void ReportTags(CustomData? data)
    {
        for (int i = data?.Tags.Count ?? 0; i > 0; i--)
        {
            _losses.Report(DiagnosticDescriptors.TagsDropped);
        }
    }

    private void ReportTags(SlideBase page)
    {
        bool isStored = _storesData && PowerSharpPartsWriter.IsStored(page, _slides);
        ReportTags(isStored ? null : page.ExistingCustomData);
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (!(isStored && page is Slide && PowerSharpPartsWriter.IsStored(shape)) && shape.ExistingCustomData is { Tags.Count: > 0 } data)
            {
                ModelNode? before = _losses.Enter(shape);
                ReportTags(data);
                _losses.Leave(before);
            }
        }
    }

    // ---- Master pages ----

    private void AddMasters()
    {
        var used = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in _slides)
        {
            if (slide.Layout is { } layout)
            {
                _ = used.Add(layout);
            }
        }

        bool keepsAll = _profile.IsTemplate || used.Count == 0;
        foreach (SlideMaster master in _presentation.Masters)
        {
            bool isWritten = false;
            foreach (SlideLayout layout in master.Layouts)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                if (keepsAll || used.Contains(layout))
                {
                    AddMasterPage(master, layout);
                    isWritten = true;
                }
                else
                {
                    // Nothing that is shown changes, so this alone does not refuse a save.
                    _losses.Report(
                        DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, ConversionLossKind.Dropped, LossSeverity.Info, "layout.unused", "omitted: no slide has the layout");
                }
            }

            if (!isWritten && master.Layouts.Count == 0 && keepsAll)
            {
                AddMasterPage(master, null);
            }
            else if (isWritten)
            {
                ModelNode? before = _losses.Enter(master);
                ReportTags(master);
                _losses.Leave(before);
            }
            else
            {
                _losses.Report(
                    DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, ConversionLossKind.Dropped, LossSeverity.Info, "master.unused", "omitted: no slide has a layout of the master");
            }
        }
    }

    private void AddMasterPage(SlideMaster master, SlideLayout? layout)
    {
        SlideBase page = (SlideBase?)layout ?? master;
        ModelNode? before = _losses.Enter(page);
        OdfThemeResolver theme = ThemeOf(page);
        _outline.Theme = theme;
        Fill background = page.GetEffectiveBackground().Fill.Value;
        ListStyle? notesStyle = _presentation.NotesMaster?.NotesStyle;
        var placeholders = new List<MasterPagePlaceholder>();
        foreach (Shape shape in page.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder)
            {
                ShapeFrame frame = shape.GetEffectiveFrame().Value;
                placeholders.Add(new MasterPagePlaceholder(placeholder.Type, new Rect2D(frame.X, frame.Y, frame.Width, frame.Height), placeholder.Orientation));
            }
        }

        _ids.AddTargets(master.Shapes.Descendants());
        if (layout is not null)
        {
            _ids.AddTargets(layout.Shapes.Descendants());
            ReportTags(layout);
        }

        var source = new MasterPageSource(
            master.Name ?? string.Empty,
            layout?.Name ?? string.Empty,
            master.Id,
            layout?.Id ?? 0,
            master.TextStyles,
            placeholders,
            NotesStyle: notesStyle,
            Background: background is SolidFill solid ? solid.Color : null,
            ShowMasterShapes: layout?.ShowMasterShapes ?? true,
            MasterShapes: (xml, context) => WriteTemplateShapes(xml, master, context, theme, master, isPlaceholder: false),
            LayoutShapes: (xml, context) =>
            {
                if (layout is not null)
                {
                    WriteTemplateShapes(xml, layout, context, theme, master, isPlaceholder: false);
                }

                WriteTemplateShapes(xml, page, context, theme, master, isPlaceholder: true);
                OdfPreservedWriter.WriteElements(xml, page, _profile, _scope);
            },
            Notes: _presentation.NotesMaster is { } notes ? new NotesPageSource([], (xml, context) => WriteNotesMaster(xml, notes, context, master)) : null)
        {
            WritesPlaceholders = false,
            LayoutTypeToken = layout?.LayoutTypeToken,
            MasterPlaceholders = layout is null || !_mastersWithPlaceholders.Add(master) ? null : (xml, context) =>
            {
                ModelNode? outer = _losses.Enter(master);
                WriteTemplateShapes(xml, master, context, ThemeOf(master), master, isPlaceholder: true);
                _losses.Leave(outer);
            },
            DrawingPageProperties = BackgroundOf(background, theme),
        };
        _masterPages.Add(page, (_masters.Add(source), master));
        _losses.Leave(before);
    }

    private List<AutomaticStyleProperty> BackgroundOf(Fill background, OdfThemeResolver theme)
    {
        var properties = new List<AutomaticStyleProperty>();
        _graphics.AddFill(properties, background, theme, new Size2D(_presentation.SlideSize.Width, _presentation.SlideSize.Height), OdfPropertyGroup.DrawingPage);
        return properties;
    }

    private void WriteTemplateShapes(XmlWriter xml, SlideBase page, MasterPageShapeContext context, OdfThemeResolver theme, SlideMaster master, bool isPlaceholder)
    {
        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = context.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsTemplate = true,
            Ids = _ids,
            WriteAttributes = isPlaceholder ? WriteBackgroundLayer : context.WriteShapeAttributes,
        };
        int order = 0;
        foreach (Shape shape in page.Shapes.Shapes)
        {
            target.Order = order++;
            if (IsPlain(shape) != isPlaceholder)
            {
                _masterShapes.Write(xml, shape, target);
            }
        }
    }

    private void WriteNotesMaster(XmlWriter xml, NotesMaster notes, MasterPageShapeContext context, SlideMaster master)
    {
        var target = new OdfShapeTarget
        {
            Theme = ThemeOf(notes),
            TextStyles = context.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsTemplate = true,
            IsNotes = true,
            Ids = _ids,
            WriteAttributes = WriteBackgroundLayer,
        };
        foreach (Shape shape in notes.Shapes.Shapes)
        {
            _masterShapes.Write(xml, shape, target);
        }
    }

    private static void WriteBackgroundLayer(XmlWriter xml)
    {
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "layer", MasterPageWriter.BackgroundObjectsLayer);
    }

    // What OutlineStyleWriter makes the styles from.
    private IReadOnlyList<ListStyle> ProvidedBy(OutlineStyleRole role, SlideMaster master)
    {
        return role switch
        {
            OutlineStyleRole.Title => [master.TextStyles.Title],
            OutlineStyleRole.Notes => _presentation.NotesMaster is { } notes ? [notes.NotesStyle] : [],
            OutlineStyleRole.Background or OutlineStyleRole.BackgroundObjects => [],
            _ => [master.TextStyles.Body],
        };
    }

    private void AddHandout()
    {
        if (_presentation.HandoutMaster is not { } handout)
        {
            return;
        }

        ModelNode? before = _losses.Enter(handout);
        var placeholders = new List<MasterPagePlaceholder>();
        foreach (Shape shape in handout.Shapes.Shapes)
        {
            if (shape.Placeholder is { } placeholder)
            {
                ShapeFrame frame = shape.GetEffectiveFrame().Value;
                placeholders.Add(new MasterPagePlaceholder(placeholder.Type, new Rect2D(frame.X, frame.Y, frame.Width, frame.Height)));
            }
        }

        OdfThemeResolver theme = ThemeOf(handout);
        OutlineStyleSet? styles = _outline.Sets.Count > 0 ? _outline.Sets[0] : null;
        _notes.AddHandoutMaster(new HandoutMasterSource(
            _presentation.NotesSize,
            placeholders,
            handout.BackgroundOrNull is not null && handout.GetEffectiveBackground().Fill.Value is SolidFill solid ? solid.Color : null,
            (xml, _) =>
            {
                foreach (Shape shape in handout.Shapes.Shapes)
                {
                    if (IsPlain(shape) && styles is not null)
                    {
                        _masterShapes.Write(xml, shape, new OdfShapeTarget { Theme = theme, TextStyles = styles, Ids = _ids, WriteAttributes = WriteBackgroundLayer });
                    }
                }
            }));
        _losses.Leave(before);
    }

    // ---- Slides ----

    private void AddSlides()
    {
        string?[] wanted = new string?[_slides.Count];
        for (int i = 0; i < wanted.Length; i++)
        {
            wanted[i] = _slides[i].Name;
        }

        IReadOnlyList<string> names = PageWriter.PlanNames(wanted);
        for (int i = 0; i < names.Count; i++)
        {
            _pageNames.Add(_slides[i], names[i]);
        }

        // Shapes that connectors and animations refer to have their identifiers before anything is written.
        for (int i = 0; i < _slides.Count; i++)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            ModelNode? before = _losses.Enter(_slides[i]);
            AddSlide(_slides[i], names[i]);
            _losses.Leave(before);
        }
    }

    private void AddSlide(Slide slide, string name)
    {
        ReportTags(slide);
        (MasterPageEntry entry, SlideMaster master) = MasterPageOf(slide);
        OdfThemeResolver theme = ThemeOf(slide);
        OdfSlideTransition transition = _transitions.Map(slide.Transition);
        PageShapeWriter? animations = _timing.ForSlide(slide, theme, transition.Page);
        _ids.AddTargets(slide.Shapes.Descendants());
        var properties = new List<AutomaticStyleProperty>(transition.Properties);
        if (slide.BackgroundOrNull is { HasContent: true })
        {
            properties.AddRange(BackgroundOf(slide.GetEffectiveBackground().Fill.Value, theme));
        }

        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = entry.TextStyles,
            Provided = role => ProvidedBy(role, master),
            Ids = _ids,
            ParagraphId = paragraph => _timing.FindId(paragraph),
        };
        var elements = new List<PageElement>
        {
            new PageShapes((xml, _) =>
            {
                foreach (Shape shape in slide.Shapes.Shapes)
                {
                    if (!OdfShapeWriter.IsDeclared(shape))
                    {
                        _shapes.Write(xml, shape, target);
                    }
                    else if (!_profile.WritesRoundTripMarkers)
                    {
                        ReportFooter(shape);
                    }
                }

                WriteDeclaredShapes(xml, slide, target);
                OdfPreservedWriter.WriteElements(xml, slide, _profile, _scope);
                _sections?.Write(xml, slide);
            }),
        };
        if (slide.CommentsOrNull is { Count: > 0 } comments)
        {
            elements.Add(new OdfCommentWriter(_profile, _scope) { Losses = _losses }.ForSlide([.. comments]));
        }

        _ = _pages.Add(new PageSource(
            name,
            entry,
            elements,
            HeaderFooterOf(slide),
            ShowMasterShapes: slide.ShowMasterShapes,
            Hidden: slide.Hidden,
            DrawingPageProperties: properties,
            Animations: animations,
            Notes: slide.Notes is { } notes ? NotesOf(notes, entry, master) : null,
            Theme: theme,
            Id: _timing.FindId(slide)));
    }

    // The date, the footer and the number are declarations of the page. With round-trip markers the shapes that they were are in ps:slide-shapes too, with their name, place and look.
    private void WriteDeclaredShapes(XmlWriter xml, Slide slide, OdfShapeTarget target)
    {
        if (!_profile.WritesRoundTripMarkers)
        {
            return;
        }

        bool isStarted = false;
        int order = 0;
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (OdfShapeWriter.IsDeclared(shape))
            {
                if (!isStarted)
                {
                    Start(xml, OdfNamespace.PowerSharp, PageReader.SlideShapes);
                    isStarted = true;
                }

                target.Order = order;
                _shapes.Write(xml, shape, target);
            }

            order++;
        }

        target.Order = null;
        if (isStarted)
        {
            xml.WriteEndElement();
        }
    }

    private (MasterPageEntry Entry, SlideMaster Master) MasterPageOf(Slide slide)
    {
        if (slide.Layout is { } layout && _masterPages.TryGetValue(layout, out (MasterPageEntry, SlideMaster) found))
        {
            return found;
        }

        // A slide without a layout, which only a damaged file has.
        SlideMaster first = _presentation.Masters[0];
        SlideBase page = first.Layouts.Count > 0 ? first.Layouts[0] : first;
        if (!_masterPages.ContainsKey(page))
        {
            AddMasterPage(first, page as SlideLayout);
        }

        return _masterPages[page];
    }

    private PageShapeWriter NotesOf(NotesSlide notes, MasterPageEntry entry, SlideMaster master)
    {
        ReportTags(notes);
        OdfThemeResolver theme = ThemeOf(notes);
        _ids.AddTargets(notes.Shapes.Descendants());
        var target = new OdfShapeTarget
        {
            Theme = theme,
            TextStyles = entry.TextStyles,
            Provided = role => ProvidedBy(role, master),
            IsNotes = true,
            Ids = _ids,
        };
        return _notes.ForSlide(new NotesSlideSource(
            [new PageShapes((xml, _) =>
            {
                ModelNode? before = _losses.Enter(notes);
                foreach (Shape shape in notes.Shapes.Shapes)
                {
                    if (!OdfShapeWriter.IsDeclared(shape))
                    {
                        _shapes.Write(xml, shape, target);
                    }
                }

                OdfPreservedWriter.WriteElements(xml, notes, _profile, _scope);
                _losses.Leave(before);
            })],
            notes.ShowMasterShapes,
            notes.BackgroundOrNull is { HasContent: true } && notes.GetEffectiveBackground().Fill.Value is SolidFill solid ? solid.Color : null,
            Theme: theme));
    }

    // The date, the footer and the number of a slide are declarations: their place and their look are those of the master page.
    private void ReportFooter(Shape shape)
    {
        if (shape.DeclaredTransform is not null)
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.footerPosition");
        }

        if (shape.Placeholder?.Type == PlaceholderType.SlideNumber && shape is ITextBodyOwner { TextBody: { } body }
            && !(body.Paragraphs.Count == 1 && body.Paragraphs[0].Items is [TextField] or []))
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "placeholder.slideNumberText");
        }
    }

    private PageHeaderFooter HeaderFooterOf(Slide slide)
    {
        SlideHeaderFooter items = slide.HeaderFooter;
        PageDateTime? date = null;
        if (items.IsDateTimeVisible && items.DateTime is { } shown)
        {
            date = new PageDateTime(shown.Field is null, shown.Text);
            if (shown.Field is { } field && field != FieldType.DateTime)
            {
                _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.field.dateTimeFormat");
            }
        }

        return new PageHeaderFooter(items.IsSlideNumberVisible, items.IsFooterVisible, items.IsDateTimeVisible, FooterText: items.IsFooterVisible ? items.FooterText : null, DateTime: date);
    }

    // ---- Files of the source ----

    private void AddRoundTripFiles()
    {
        if (_storesData)
        {
            PowerSharpPartsWriter.Write(_presentation, _slides, AddFile, _scope);
        }
    }

    private void AddKeptFiles()
    {
        if (_presentation.OdfSource is not { } source)
        {
            return;
        }

        foreach (OdfKeptFile file in source.Files)
        {
            if (file.Path.StartsWith(PowerSharpPartsWriter.Folder, StringComparison.Ordinal))
            {
                // Data of an earlier save that the load was told not to use: next to the slides of this save they would be wrong.
                _profile.Omit(OdfTargetProfile.OmissionCode, "kept.powerSharpData");
                continue;
            }

            if (CanKeep(file.Path, isDirectory: false))
            {
                AddFile(file.Path, file.MediaType, _presentation.Blobs.Get(file.Id));
            }
        }

        foreach ((string path, string mediaType) in source.Directories)
        {
            if (CanKeep(path, isDirectory: true))
            {
                AddDirectory(path, mediaType);
            }
        }

        // What an encrypted document signs is not what a plain one has, and the reverse.
        _ = OdfMacroPreserver.Write(
            source.Macros,
            AddFile,
            AddDirectory,
            _ => _losses.Report(DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged, "odf.macroSignature"),
            _presentation.Blobs,
            _scope,
            keepsSignatures: !_profile.IsFlat && !source.IsEncrypted && _options.Encryption.OpenPgpRecipients.Count == 0 && _presentation.ExistingSecurity is not { HasPassword: true });
    }

    // A damaged document has paths that no package can have, and an archive can have two files whose names differ only in the case of letters.
    private bool CanKeep(string path, bool isDirectory)
    {
        if (OdfPackageWriter.FindPathError(path, isDirectory) is null && !_paths.Contains(path))
        {
            return true;
        }

        if (!_files.Exists(file => file.Path == path))
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "kept.path");
        }

        return false;
    }

    // ---- Parts ----

    private IEnumerable<(OdfRootKind Kind, Action<XmlWriter> Write, IReadOnlyCollection<OdfNamespace>? Declare)> Parts()
    {
        yield return (OdfRootKind.Content, WriteContent, null);
        yield return (OdfRootKind.Styles, WriteStyles, null);
        yield return (OdfRootKind.Meta, xml => OdfMetaWriter.Write(xml, _properties, _profile, _scope, source: _presentation.OdfSource?.Template), null);
        yield return (OdfRootKind.Settings, WriteSettings, OdfSettingsWriter.AlsoDeclare);
    }

    private void WriteContent(XmlWriter xml)
    {
        ReportKept();
        if (_presentation.OdfSource is { } source)
        {
            OdfMacroPreserver.WriteScriptsElement(source.Macros, xml, _presentation.Blobs, _scope);
        }

        Section(xml, "font-face-decls", _fonts.Write);
        Section(xml, "automatic-styles", _contentStyles.Write);
        Start(xml, OdfNamespace.Office, "body");
        Start(xml, OdfNamespace.Office, "presentation");
        _pages.WriteDeclarations(xml);
        _pages.WritePages(xml);
        WriteShow(xml);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteStyles(XmlWriter xml)
    {
        Section(xml, "font-face-decls", _fonts.Write);
        Section(
            xml,
            "styles",
            _graphics.WriteResources,
            WriteDefaults,
            _outline.Write,
            _masters.WritePresentationLayouts,
            writer =>
            {
                foreach (OdfTableWriter table in _tables)
                {
                    table.WriteTemplates(writer);
                }
            });
        Section(xml, "automatic-styles", _masters.WritePageLayouts, _masterStyles.Write);
        _masters.HasHiddenShapes = _masterShapes.HasHidden || _shapes.HasHidden;
        Section(xml, "master-styles", writer => _masters.WriteMasterPages(writer, _notes.WriteHandoutMaster));
    }

    // The text defaults of the model, where a program would use its own.
    private static void WriteDefaults(XmlWriter xml)
    {
        Start(xml, OdfNamespace.Style, "default-style");
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "family", "graphic");
        Start(xml, OdfNamespace.Style, "graphic-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "stroke", "none");
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "fill", "none");
        xml.WriteEndElement();
        Start(xml, OdfNamespace.Style, "paragraph-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "tab-stop-distance", OdfLength.Format(TextDefaults.TabSize));
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "writing-mode", "lr-tb");
        xml.WriteEndElement();
        Start(xml, OdfNamespace.Style, "text-properties");
        MasterPageWriter.Attribute(xml, OdfNamespace.Fo, "font-size", "18pt");
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteShow(XmlWriter xml)
    {
        var writer = new OdfSettingsWriter(_profile, _scope) { Losses = _losses };
        var names = new List<string>(_slides.Count);
        foreach (Slide slide in _slides)
        {
            names.Add(_pageNames[slide]);
        }

        var shows = new List<OdfCustomShow>();
        if (_presentation.CustomShowsOrNull is { } customShows)
        {
            foreach (CustomShow show in customShows)
            {
                shows.Add(OdfCustomShow.From(show, _slides, names));
            }
        }

        _ = writer.WritePresentationSettings(xml, _presentation.ExistingSlideShow, names, shows);
    }

    private void WriteSettings(XmlWriter xml)
    {
        ViewProperties view = _presentation.ViewPropertiesForReading;
        var guides = new List<OdfGuide>();
        if (view.Slide is { } slideView)
        {
            foreach (DrawingGuide guide in slideView.Guides)
            {
                guides.Add(new OdfGuide(guide.Orientation == DrawingGuideOrientation.Vertical, guide.Position));
            }
        }

        var settings = new OdfViewSettings(
            SnapToGrid: view.Slide?.SnapToGrid,
            SnapToObjectFrame: view.Slide?.SnapToObjects,
            GridSpacing: view.GridSpacing,
            Guides: guides.Count > 0 ? guides : null);
        _ = new OdfSettingsWriter(_profile, _scope) { Losses = _losses }.WriteSettings(
            xml, settings, _presentation.PrintForReading, null, OdfSettingsReader.Preserved(_presentation, _scope));
    }

    // The macros and the settings have their own writers; anything else of the document has no place that is known.
    private void ReportKept()
    {
        if (!_presentation.Settings.HasPreserved)
        {
            return;
        }

        foreach (PreservedPayload payload in _presentation.Settings.Preserved)
        {
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Element } && OdfNamespaces.Identify(payload.NamespaceUri) != OdfNamespace.Config)
            {
                _profile.Omit(OdfTargetProfile.OmissionCode, "kept." + payload.LocalName);
            }
        }
    }

    private sealed record OutputFile(string Path, string MediaType, IBlobSource? Source);
}
