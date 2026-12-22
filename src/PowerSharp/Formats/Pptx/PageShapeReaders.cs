// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.RichText;
using PowerSharp.Shapes;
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
/// An element without a reader is preserved as it was read: the graphic data of charts, SmartArt, OLE objects, media and zooms, whose chapters register it later.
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
        static readers => readers.Tables.Register(readers.Seams),
        static readers => readers.Ink.Register(readers.Seams),
    ];

    private readonly IHyperlinkReadHost _hyperlinks;
    private readonly Dictionary<Shape, TextBodyReadResult> _textDetails = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the readers of one page part.</summary>
    /// <param name="blips">What resolves the image relationships of the part.</param>
    /// <param name="hyperlinks">What resolves the hyperlink relationships of the part.</param>
    /// <param name="contentParts">What resolves the relationship of a <c>p:contentPart</c>, or <see langword="null"/> to keep every content part as it is in the file.</param>
    /// <param name="inkParts">What opens an ink part that <paramref name="contentParts"/> found, or <see langword="null"/> to model no ink.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blips"/> or <paramref name="hyperlinks"/> is <see langword="null"/>.</exception>
    public PageShapeReaders(IBlipReadHost blips, IHyperlinkReadHost hyperlinks, ContentPartResolver? contentParts = null, InkPartOpener? inkParts = null)
    {
        ArgumentNullException.ThrowIfNull(blips);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        _hyperlinks = hyperlinks;
        Blips = blips;
        NonVisual = new NonVisualPropertiesReader(hyperlinks);
        Pictures = new PicReader(NonVisual, blips);
        Tables = new TableReader(blips, NonVisual, Transforms) { TextBodyReader = new CellTextBodyMapping(hyperlinks, imageReadHost: blips).Read };
        Ink = new InkContentPartMapping(NonVisual, contentParts ?? (static _ => null), inkParts ?? (static _ => null));
        State = new ShapeReadState { NonVisual = NonVisual, Transforms = Transforms, Geometries = Geometries };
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

    /// <summary>Gets the reader of the tables.</summary>
    public TableReader Tables { get; }

    /// <summary>Gets the mapping of ink, which the writers use too, because it keeps what the model cannot hold of an ink part.</summary>
    public InkContentPartMapping Ink { get; }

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

    /// <summary>Completes the shapes of a page once its part was read to the end (see the remarks of the class). A second call does nothing new.</summary>
    /// <param name="page">The page.</param>
    public void Complete(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Tables.CompleteFrames();
        Presentation presentation = page.HomePresentation;
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (ShapeStyleReference.Of(shape) is { } style)
            {
                Register(presentation, style);
            }

            switch (shape)
            {
                case Table table:
                    RegisterHolders(presentation, table);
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
                if (cell.TextBody is { } body)
                {
                    RegisterHolders(presentation, body);
                }
            }
        }
    }

    private static void RegisterHolders(Presentation presentation, TextBody body)
    {
        Register(presentation, body);
        Register(presentation, body.Properties);
        Register(presentation, body.ListStyle);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            Register(presentation, paragraph);
            Register(presentation, paragraph.Properties);
            foreach (InlineItem item in paragraph.Items)
            {
                Register(presentation, item);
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

    private static void Register(Presentation presentation, ModelNode node)
    {
        if (node.HasPreserved)
        {
            presentation.RegisterPreservedHolder(node);
        }
    }

    // p:txBody of p:sp. The list style is kept as raw XML until its mapper exists (T11.04.01).
    private bool ReadTextBody(ShapeReadServices services, PptxPartReader reader, Shape shape)
    {
        if (shape is not ITextBodyOwner { TextBody: null } owner)
        {
            return false;
        }

        TextBody body = TextBodyReader.Read(services.Context, reader, _hyperlinks, out TextBodyReadResult details, services.Recorder, listStyle: null, Blips);
        owner.SetTextBody(body);
        _textDetails[shape] = details;
        return true;
    }
}
