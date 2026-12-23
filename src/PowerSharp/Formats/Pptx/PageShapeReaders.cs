// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Media;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The readers of the shapes of one page part, as the loader registers them with the shape-tree read (spec 09 section 5.1, spec 21 section 6.2, FR-PPTX-021, T21.22.03): one instance for each
/// part, because the readers look relationships up in the part and keep what the model cannot hold for its save. <see cref="PageShapeWriters"/> is its counterpart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registration.</b> The table below has one line for each mapper, and an architecture test fails when a mapper of <c>Formats/Pptx</c> is neither reached from it nor listed with the task that will
/// register it. The non-visual properties come first: the name, the identifier and the placeholder of a shape are the base that the links between pages, the comments and the other mappers build on.
/// An element without a reader is preserved as it was read: graphic data that no chapter knows, for example.
/// </para>
/// <para>
/// <b>Formatting.</b> <see cref="ShapeFormatReader"/> reads the whole <c>p:spPr</c> and <c>p:grpSpPr</c>: the transform, the geometry, the fill, the line, the effects and 3D. A connector needs no line
/// of its own: its ends are non-visual properties, and the rest of it is <c>p:spPr</c>.
/// </para>
/// <para>
/// <b>After the read.</b> <see cref="Complete"/> is called once the part was read to its end: a table takes over what follows <c>a:graphic</c> in its frame, and the nodes inside text bodies and tables
/// that hold preserved content go to the inventory of the presentation (FR-PPTX-110). The instance then stays with the source page (<see cref="SourcePage.Readers"/>), because the writers put back what
/// the readers kept.
/// </para>
/// </remarks>
internal sealed class PageShapeReaders
{
    private const string Xfrm = "xfrm";

    private static readonly Action<PageShapeReaders>[] s_registrations =
    [
        static readers => readers.NonVisual.Register(readers.Seams),
        static readers => new ShapeFormatReader(readers.Blips).Register(readers.Seams, readers.Transforms, readers.Geometries),
        static readers => readers.Seams.RegisterChild(ShapeElementKind.GraphicFrame, Xfrm, readers.Transforms.CreateGraphicFrameReader()),
        static readers => readers.Seams.RegisterChild(ShapeElementKind.ContentPart, Xfrm, readers.Transforms.CreateGraphicFrameReader()),
        static readers => readers.Seams.RegisterChild(ShapeElementKind.Sp, PageShapeWriters.TextBodyName, readers.ReadTextBody),
        static readers => ShapeStyleMapper.Register(readers.Seams),
        static readers => readers.Pictures.Register(readers.Seams),
        static readers => readers.Media.Register(readers.Pictures),
        static readers => readers.Tables.Register(readers.Seams),
        static readers => readers.Ink.Register(readers.Seams),
        static readers => readers.Zooms.Register(readers.Seams),
        static readers => readers.SummaryZooms.Register(readers.Seams),
        static readers => readers.LegacyDiagrams.Register(readers.Seams),
        static readers => readers.Ole.Register(readers.Seams),
        static readers => readers.Models.Register(readers.Seams),
        static readers => readers.SmartArt.Register(readers.Seams),
        static readers => readers.Charts.Register(readers.Seams),
    ];

    private readonly IHyperlinkReadHost _hyperlinks;
    private readonly ListStyleElementReader _listStyles;
    private readonly Dictionary<Shape, TextBodyReadResult> _textDetails = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Shape> _shapes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, (ExtensionListLayout? Extensions, bool DeclaredBackgroundFill)> _clones = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the readers of one page part.</summary>
    /// <param name="blips">What resolves the image relationships of the part.</param>
    /// <param name="hyperlinks">What resolves the hyperlink relationships of the part.</param>
    /// <param name="contentParts">What resolves the relationship of a <c>p:contentPart</c>, or <see langword="null"/> to keep every content part as it is in the file.</param>
    /// <param name="inkParts">What opens an ink part that <paramref name="contentParts"/> found, or <see langword="null"/> to model no ink.</param>
    /// <param name="objects">The presentation and the parts that zooms, embedded objects and controls refer to, or <see langword="null"/> to keep them as they are in the file.</param>
    /// <param name="diagrams">The parts of the SmartArt diagrams of the part, or <see langword="null"/> to keep every diagram as it is in the file.</param>
    /// <param name="charts">The chart parts of the part, or <see langword="null"/> to keep every chart as it is in the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blips"/> or <paramref name="hyperlinks"/> is <see langword="null"/>.</exception>
    public PageShapeReaders(
        IBlipReadHost blips,
        IHyperlinkReadHost hyperlinks,
        ContentPartResolver? contentParts = null,
        InkPartOpener? inkParts = null,
        ObjectReadBindings? objects = null,
        DiagramPartResolver? diagrams = null,
        ChartPartResolver? charts = null)
    {
        ArgumentNullException.ThrowIfNull(blips);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        _hyperlinks = hyperlinks;
        _listStyles = ListStyleMapper.CreateReader(hyperlinks, blips);
        Blips = blips;
        NonVisual = new NonVisualPropertiesReader(hyperlinks);
        Pictures = new PicReader(NonVisual, blips);
        Media = new MediaElementReader(NonVisual, Transforms, Geometries, blips, objects);
        Tables = new TableReader(blips, NonVisual, Transforms) { TextBodyReader = new CellTextBodyMapping(hyperlinks, listStyleReader: _listStyles, imageReadHost: blips).Read };
        Ink = new InkContentPartMapping(NonVisual, contentParts ?? (static _ => null), inkParts ?? (static _ => null));
        Zooms = new ZoomMapping(NonVisual, Transforms, blips, objects);
        SummaryZooms = new SummaryZoomMapping(NonVisual, Transforms, blips, objects);
        LegacyDiagrams = new LegacyDiagramMapping(NonVisual, Transforms, objects);
        Ole = new OleObjectReader(NonVisual, Transforms, blips, objects);
        Models = new Model3DMapping(NonVisual, Transforms, blips, objects);
        Controls = new ActiveXControlMapping(blips, objects);
        SmartArt = new SmartArtFrameReader(NonVisual, Transforms, diagrams);
        Charts = new ChartFrameReader(NonVisual, Transforms, charts);
        State = new ShapeReadState { NonVisual = NonVisual, Transforms = Transforms, Geometries = Geometries, Carried = new CarriedShapes() };
        foreach (Action<PageShapeReaders> register in s_registrations)
        {
            register(this);
        }
    }

    /// <summary>Gets the seams of the shape-tree read with every reader of the table.</summary>
    public ShapeTreeSeams Seams { get; } = new();

    /// <summary>Gets what resolves the image relationships of the part.</summary>
    public IBlipReadHost Blips { get; }

    /// <summary>Gets the reader of the non-visual properties.</summary>
    public NonVisualPropertiesReader NonVisual { get; }

    /// <summary>Gets the transforms of the shapes as they were read.</summary>
    public ShapeTransformTable Transforms { get; } = new();

    /// <summary>Gets the geometry of the shapes as it was read.</summary>
    public ShapeGeometryTable Geometries { get; } = new();

    /// <summary>Gets the reader of the pictures, which keeps what the model cannot hold of them.</summary>
    public PicReader Pictures { get; }

    /// <summary>Gets the reader of audio and video frames.</summary>
    public MediaElementReader Media { get; }

    /// <summary>Gets the reader of the tables.</summary>
    public TableReader Tables { get; }

    /// <summary>Gets the mapping of ink, which the writers use too, because it keeps what the model cannot hold of an ink part.</summary>
    public InkContentPartMapping Ink { get; }

    /// <summary>Gets the mapping of slide and section zooms, which the writers use too.</summary>
    public ZoomMapping Zooms { get; }

    /// <summary>Gets the mapping of summary zooms, which the writers use too.</summary>
    public SummaryZoomMapping SummaryZooms { get; }

    /// <summary>Gets the mapping of legacy diagrams, which the writers use too.</summary>
    public LegacyDiagramMapping LegacyDiagrams { get; }

    /// <summary>Gets the reader of embedded and linked objects, which the writers use too.</summary>
    public OleObjectReader Ole { get; }

    /// <summary>Gets the mapping of the 3D models.</summary>
    public Model3DMapping Models { get; }

    /// <summary>Gets the mapping of the controls of the page, which the writers use too.</summary>
    public ActiveXControlMapping Controls { get; }

    /// <summary>Gets the reader of SmartArt frames, which the writers use too.</summary>
    public SmartArtFrameReader SmartArt { get; }

    /// <summary>Gets the reader of chart frames, which the writers use too.</summary>
    public ChartFrameReader Charts { get; }

    /// <summary>Gets what the readers keep beside the model for the save of the part.</summary>
    public ShapeReadState State { get; }

    /// <summary>Gets what the read of the text of a shape kept beside its body.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The details, or <see langword="null"/> when the text of the shape was not read by this instance.</returns>
    public TextBodyReadResult? GetTextDetails(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _textDetails.GetValueOrDefault(shape);
    }

    /// <summary>Sets what is kept beside the text of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="details">The details.</param>
    internal void SetTextDetails(Shape shape, TextBodyReadResult details)
    {
        _textDetails[shape] = details;
    }

    /// <summary>Creates readers that read nothing: the tables of one write, which <see cref="CopyForWrite"/> fills.</summary>
    /// <returns>The readers.</returns>
    internal static PageShapeReaders CreateForWrite()
    {
        return new PageShapeReaders(HyperlinkTargets.None, HyperlinkTargets.None);
    }

    /// <summary>Finds the page whose readers keep the state of a shape: the page the shape, or the original of a clone, was read from, wherever the shape is now.</summary>
    /// <param name="presentation">The presentation of the shape.</param>
    /// <param name="shape">The shape, which may have been removed.</param>
    /// <returns>Where the state is, also for a shape that was imported from another presentation, or <see langword="null"/> for a shape that was made in memory.</returns>
    internal static ShapeHome? FindHome(Presentation presentation, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(shape);
        if (presentation.ImportedShapes.TryGetValue(shape, out ShapeHome? imported))
        {
            return imported;
        }

        if (presentation.SourcePackage is not { } source)
        {
            return null;
        }

        if (shape.Tree?.Parent is SlideBase page && source.Pages.TryGetValue(page, out SourcePage? own) && own.Readers.Holds(shape))
        {
            return own.Home;
        }

        foreach (SourcePage other in source.Pages.Values)
        {
            if (other.Readers.Holds(shape))
            {
                return other.Home;
            }
        }

        return null;
    }

    /// <summary>Finds the part whose relationships the preserved content of a page itself names.</summary>
    /// <param name="presentation">The presentation of the page.</param>
    /// <param name="page">The page.</param>
    /// <returns>Where the part was read, or <see langword="null"/> for a page that was made in memory.</returns>
    internal static ShapeHome? FindPageHome(Presentation presentation, SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(page);
        return presentation.SourcePackage?.Pages.TryGetValue(page, out SourcePage? source) == true
            ? source.Home
            : presentation.CopiedPages.TryGetValue(page, out ShapeHome? copied) ? copied : null;
    }

    /// <summary>Returns whether these readers keep the state of a shape: it was read by them, or it is a clone of such a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the state is here.</returns>
    internal bool Holds(Shape shape)
    {
        return _shapes.Contains(shape) || _clones.ContainsKey(shape);
    }

    /// <summary>Returns whether a shape is a clone whose state these readers keep.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a clone.</returns>
    internal bool IsClone(Shape shape)
    {
        return _clones.ContainsKey(shape);
    }

    /// <summary>Copies the state of a shape to its clone. The text details are copied node by node (<see cref="ShapeReadStateCloner"/>).</summary>
    /// <param name="source">A shape that these readers hold.</param>
    /// <param name="clone">Its clone, on any page.</param>
    /// <param name="layout">The layout of the part that these readers read.</param>
    /// <param name="target">The readers that hold the clone: these ones, except for an import into another presentation.</param>
    internal void CopyToClone(Shape source, Shape clone, PagePartLayout layout, PageShapeReaders target)
    {
        CopyTables(source, clone, target);
        target._clones[clone] = GetLists(source, layout);
    }

    /// <summary>Copies the state of a shape to the tables of a write (<see cref="CreateForWrite"/>).</summary>
    /// <param name="shape">The shape that is written.</param>
    /// <param name="target">The tables.</param>
    /// <param name="layout">The layout of the part that these readers read, or <see langword="null"/> when that is the part that is written.</param>
    /// <param name="mapRelationship">Translates the relationships of the part that these readers read, or <see langword="null"/> when that is the part that is written.</param>
    internal void CopyForWrite(Shape shape, PageShapeReaders target, PagePartLayout layout, Func<string, string?>? mapRelationship)
    {
        CopyTables(shape, shape, target);
        if (_textDetails.TryGetValue(shape, out TextBodyReadResult? text))
        {
            target._textDetails[shape] = text;
        }

        if (mapRelationship is not null || _clones.ContainsKey(shape))
        {
            (ExtensionListLayout? extensions, bool declaredBackgroundFill) = GetLists(shape, layout);
            target.State.Carried!.Set(shape, new CarriedShape(extensions, declaredBackgroundFill, layout.AlternateContent, mapRelationship));
        }
    }

    private (ExtensionListLayout? Extensions, bool DeclaredBackgroundFill) GetLists(Shape shape, PagePartLayout layout)
    {
        return _clones.TryGetValue(shape, out (ExtensionListLayout? Extensions, bool DeclaredBackgroundFill) kept)
            ? kept
            : (layout.ShapeExtensionLists.GetValueOrDefault(shape), layout.ShapesDeclaringBackgroundFill.Contains(shape));
    }

    private void CopyTables(Shape from, Shape to, PageShapeReaders target)
    {
        NonVisual.CopyPreservation(from, to, target.NonVisual);
        Transforms.CopyRead(from, to, target.Transforms);
        Geometries.CopyRead(from, to, target.Geometries);
        Pictures.CopyPreservation(from, to, target.Pictures);
        Media.CopyPreservation(from, to, target.Media);
        Ink.CopyPreservation(from, to, target.Ink);
        Zooms.CopyPreservation(from, to, target.Zooms);
        SummaryZooms.CopyPreservation(from, to, target.SummaryZooms);
        LegacyDiagrams.CopyPreservation(from, to, target.LegacyDiagrams);
        Ole.CopyPreservation(from, to, target.Ole);
        Models.CopyPreservation(from, to, target.Models);
        SmartArt.CopyPreservation(from, to, target.SmartArt);
        Charts.CopyPreservation(from, to, target.Charts);
    }

    /// <summary>Completes the shapes of a page once its part was read to the end (see the remarks of the class). A second call does nothing new.</summary>
    /// <param name="page">The page.</param>
    public void Complete(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Tables.CompleteFrames();
        Zooms.CompleteFrames();
        SummaryZooms.CompleteFrames();
        LegacyDiagrams.CompleteFrames();
        Ole.CompleteFrames();
        Models.CompleteFrames();
        SmartArt.CompleteFrames();
        Charts.CompleteFrames();
        Presentation presentation = page.HomePresentation;
        foreach (Shape shape in page.Shapes.Descendants())
        {
            _ = _shapes.Add(shape);
            if (ShapeStyleReference.Of(shape) is { } style)
            {
                Register(presentation, style);
            }

            ModelNode? format = shape switch
            {
                AutoShape autoShape => autoShape.FormatOrNull,
                Connector connector => connector.FormatOrNull,
                PictureFrame picture => picture.FormatOrNull,
                GroupShape group => group.FormatOrNull,
                _ => null,
            };
            if (format is not null)
            {
                Register(presentation, format);
            }

            switch (shape)
            {
                case Table table:
                    RegisterHolders(presentation, table);
                    break;
                case SmartArtFrame { Diagram: { } diagram }:
                    RegisterHolders(presentation, diagram);
                    break;
                case ChartFrame { ChartIfRead: { } chart }:
                    ChartFrameReader.RegisterHolders(presentation, chart);
                    break;
                case AutoShape { TextBody: { } body }:
                    RegisterHolders(presentation, body);
                    break;
                default:
                    break;
            }
        }
    }

    private static void RegisterHolders(Presentation presentation, Table table)
    {
        Register(presentation, table);
        if (TablePreservation.TryGet(table, out TablePreservation? kept))
        {
            foreach (TableElementNode node in kept.Nodes)
            {
                Register(presentation, node);
            }
        }

        foreach (TableColumn column in table.Columns)
        {
            Register(presentation, column);
        }

        foreach (TableRow row in table.Rows)
        {
            Register(presentation, row);
            foreach (TableCell cell in row.CellList)
            {
                Register(presentation, cell);
                if (cell.FormatOrNull is { } format)
                {
                    Register(presentation, format);
                }

                if (cell.TextBody is { } body)
                {
                    RegisterHolders(presentation, body);
                }
            }
        }
    }

    private static void RegisterHolders(Presentation presentation, SmartArtDiagram diagram)
    {
        SmartArtDataModel data = diagram.Data;
        Register(presentation, data);
        Register(presentation, data.PointList);
        Register(presentation, data.ConnectionList);
        Register(presentation, data.Background.Area);
        Register(presentation, data.Background.Whole);
        foreach (SmartArtPoint point in data.Points)
        {
            Register(presentation, point);
            RegisterHolders(presentation, point.ShapeProperties);
            if (point.PropertySet is { } set)
            {
                Register(presentation, set);
                if (set.Style is { } style)
                {
                    Register(presentation, style);
                }

                if (set.LayoutVariables is { } variables)
                {
                    Register(presentation, variables);
                    foreach (PointLayoutVariable variable in variables.Variables)
                    {
                        Register(presentation, variable);
                    }
                }
            }

            if (point.TextBody is { } text)
            {
                RegisterHolders(presentation, text);
            }
        }

        foreach (SmartArtConnection connection in data.Connections)
        {
            Register(presentation, connection);
        }

        if (diagram.DrawingIfRead is { } drawing)
        {
            RegisterHolders(presentation, drawing);
        }
    }

    // A drawing that is read after the load is registered then.
    internal static void RegisterHolders(Presentation presentation, SmartArtDrawing drawing)
    {
        Register(presentation, drawing);
        Register(presentation, drawing.GroupPropertiesNode);
        foreach (SmartArtDrawingShape shape in drawing.Shapes)
        {
            Register(presentation, shape);
            RegisterHolders(presentation, shape.Properties);
            if (shape.Style is { } style)
            {
                Register(presentation, style);
            }

            if (shape.Text is { } text)
            {
                RegisterHolders(presentation, text);
            }
        }
    }

    private static void RegisterHolders(Presentation presentation, SmartArtShapeProperties? properties)
    {
        if (properties is not null)
        {
            Register(presentation, properties);
            Register(presentation, properties.Format);
        }
    }

    internal static void RegisterHolders(Presentation presentation, TextBody body)
    {
        Register(presentation, body);
        Register(presentation, body.Properties);
        foreach (ModelNode node in ListStyleMapper.NodesOf(body.ListStyle))
        {
            Register(presentation, node);
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            Register(presentation, paragraph);
            RegisterParagraphProperties(presentation, paragraph.Properties);
            foreach (InlineItem item in paragraph.Items)
            {
                Register(presentation, item);
                if (item is TextField { ParagraphProperties: { } fieldParagraph })
                {
                    RegisterParagraphProperties(presentation, fieldParagraph);
                }

                RunProperties? properties = item switch
                {
                    Run run => run.Properties,
                    LineBreak lineBreak => lineBreak.Properties,
                    TextField field => field.Properties,
                    _ => null,
                };
                if (properties is not null)
                {
                    Register(presentation, properties);
                }
            }

            Register(presentation, paragraph.EndProperties);
        }
    }

    // a:pPr and the default run properties in it.
    private static void RegisterParagraphProperties(Presentation presentation, ParagraphProperties properties)
    {
        Register(presentation, properties);
        if (properties.DefaultRunPropertiesOrNull is { } run)
        {
            Register(presentation, run);
        }
    }

    private static void Register(Presentation presentation, ModelNode node)
    {
        if (node.HasPreserved)
        {
            presentation.RegisterPreservedHolder(node);
        }
    }

    // p:txBody of p:sp.
    private bool ReadTextBody(ShapeReadServices services, PptxPartReader reader, Shape shape)
    {
        if (shape is not ITextBodyOwner { TextBody: null } owner)
        {
            return false;
        }

        TextBody body = TextBodyReader.Read(services.Context, reader, _hyperlinks, out TextBodyReadResult details, services.Recorder, _listStyles, Blips);
        owner.SetTextBody(body);
        _textDetails[shape] = details;
        return true;
    }

}

/// <summary>The hosts of readers that read nothing.</summary>
internal static class HyperlinkTargets
{
    /// <summary>Gets a part without relationships.</summary>
    public static NoTargets None { get; } = new();

    /// <summary>A part without relationships.</summary>
    internal sealed class NoTargets : IBlipReadHost, IHyperlinkReadHost
    {
        public Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }

        public Slide? FindSlide(PartName part)
        {
            return null;
        }

        public CustomShow? FindCustomShow(uint id)
        {
            return null;
        }

        public bool TryReadAudio(Relationship relationship, out ReadOnlyMemory<byte> wav)
        {
            wav = default;
            return false;
        }
    }
}
