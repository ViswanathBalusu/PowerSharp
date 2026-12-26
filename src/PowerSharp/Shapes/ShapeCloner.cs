// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes.Effective;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Shapes;

/// <summary>
/// Copies a shape with everything inside it for a place in the same presentation (spec 09 section 6.15, FR-SHP-253, T09.08.06), or with a <see cref="ShapeImporter"/> in another one (FR-SHP-254). The constructor makes the detached copy, in the order of the section: the
/// shapes, their content, and the preserved payloads with their relationships remapped. <see cref="ShapeCollection.InsertClone{T}(int, T, PowerSharp.Primitives.Geometry.Point2D?)"/> then gives the copy its IDs, calls <see cref="ApplyIdentity"/>, inserts it
/// and calls <see cref="CopyKeptState"/>.
/// </summary>
/// <remarks>
/// <b>Completeness.</b> A shape kind or a node without a copy here is an error, not a silent loss: <see cref="Create"/> throws for a kind it does not know. State that a file format keeps beside the model is
/// copied by the listeners of <see cref="Presentation.RegisterShapeCloneListener"/>; the parts of a table (<see cref="TablePreservation"/>), which hang under the table itself, are copied here.
/// </remarks>
internal sealed class ShapeCloner
{
    private readonly Presentation _presentation;
    private readonly SlideBase? _sourcePage;
    private readonly SlideBase? _targetPage;
    private readonly TextCloneMap _map;
    private readonly bool _isCheck;
    private readonly ShapeImporter? _importer;
    private readonly List<(ModelNode Source, ModelNode Clone)> _nodes = [];
    private readonly List<(Shape Source, Shape Clone)> _shapes = [];

    /// <summary>Copies a shape. The model is not changed.</summary>
    /// <param name="presentation">The presentation of the shape and of the target.</param>
    /// <param name="source">The shape.</param>
    /// <param name="target">The tree that is to receive the copy.</param>
    /// <exception cref="InvalidOperationException">The content of the shape refers to parts of its page and cannot be carried to the page of <paramref name="target"/>.</exception>
    public ShapeCloner(Presentation presentation, Shape source, ShapeTree target)
        : this(presentation, source, target, isCheck: false)
    {
    }

    /// <summary>Copies a shape of another presentation. The models are not changed.</summary>
    /// <param name="importer">What brings along what the shape refers to in its presentation.</param>
    /// <param name="source">The shape.</param>
    /// <param name="target">The tree that is to receive the copy.</param>
    /// <exception cref="InvalidOperationException">The shape cannot be without its presentation.</exception>
    public ShapeCloner(ShapeImporter importer, Shape source, ShapeTree target)
        : this(importer.Target, source, target, isCheck: false, importer)
    {
    }

    private ShapeCloner(Presentation presentation, Shape source, ShapeTree target, bool isCheck, ShapeImporter? importer = null)
    {
        _importer = importer;
        _isCheck = isCheck;
        _presentation = presentation;
        _sourcePage = (source.Tree ?? source.IdTree)?.Parent as SlideBase;
        _targetPage = target.Parent as SlideBase;
        _map = importer is null ? new TextCloneMap(MapRelationship) : new TextCloneMap(importer.MapRelationship, importer.MapTarget, image => importer.Images.Map(image), importer.MapPayload);

        List<Shape> originals = ShapeCollection.ListSubtrees([source]);
        var clones = new Dictionary<Shape, Shape>(originals.Count, ReferenceEqualityComparer.Instance);
        bool onTemplate = _targetPage is SlideLayout or SlideMaster;
        foreach (Shape original in originals)
        {
            importer?.Enter(original);
            int place = _nodes.Count;
            Shape clone = Create(original);
            CopyProperties(original, clone, onTemplate);
            clones.Add(original, clone);
            _shapes.Add((original, clone));
            // The copy of a chart lists its texts while it is made; the frame goes before them.
            _nodes.Insert(place, (original, clone));
            CopyContent(original, clone);
            importer?.MapContent(clone);
            if (!ReferenceEquals(original, source))
            {
                // In paint order, so each child goes behind the siblings that were copied before it.
                ((GroupShape)clones[original.ParentGroup!]).Shapes.AttachLastForRead(clone);
            }
        }

        // The payloads of a group come after its children, whose insertion moves the anchors.
        foreach ((Shape original, Shape clone) in _shapes)
        {
            importer?.Enter(original);
            TextCloning.CopyPreserved(original, clone, _map);
        }

        importer?.CarryLinkExtensions(_nodes);

        Root = clones[source];
    }

    /// <summary>Gets the copy of the shape.</summary>
    public Shape Root { get; }

    /// <summary>
    /// Checks that a shape can move to another page as it is: nothing that it keeps refers to a part of its page by a relationship. It copies the shape to find out, which visits the same nodes and payloads as a
    /// clone.
    /// </summary>
    /// <param name="presentation">The presentation of the shape.</param>
    /// <param name="source">The shape.</param>
    /// <param name="target">The tree of the other page.</param>
    /// <exception cref="InvalidOperationException">The shape is bound to its page.</exception>
    public static void ThrowIfBoundToPage(Presentation presentation, Shape source, ShapeTree target)
    {
        _ = new ShapeCloner(presentation, source, target, isCheck: true);
    }

    /// <summary>
    /// Writes the new IDs into what refers to them, once every shape of the copy has its ID: the connector ends whose target was copied too lead to the copy, the others are free, and elements that are kept
    /// as raw XML carry the new ID and creation ID.
    /// </summary>
    public void ApplyIdentity()
    {
        var newIds = new Dictionary<uint, uint>(_shapes.Count);
        foreach ((Shape original, Shape clone) in _shapes)
        {
            if (original.HasId)
            {
                _ = newIds.TryAdd(original.Id, clone.Id);
            }
        }

        foreach ((Shape original, Shape clone) in _shapes)
        {
            switch (clone)
            {
                case Connector connector:
                    var from = (Connector)original;
                    connector.SetEndsAsRead(Rewrite(from.Start), Rewrite(from.End));
                    break;
                case UnknownShape unknown:
                    unknown.ReplaceElement(PreservedShapeIds.Replace(unknown.Element, unknown.Id, unknown.CreationId));
                    break;
                case UnknownContentPart part:
                    part.ReplaceElement(PreservedShapeIds.Replace(part.Element, part.Id, part.CreationId));
                    break;
                default:
                    break;
            }
        }

        ConnectionEnd? Rewrite(ConnectionEnd? end)
        {
            return end is { } glue && newIds.TryGetValue(glue.ShapeId, out uint id) ? new ConnectionEnd(id, glue.SiteIndex) : null;
        }
    }

    /// <summary>Copies the effects of the shapes to the page of the clones.</summary>
    public void CopyAnimations()
    {
        if (_sourcePage is null || _targetPage is null || PowerSharp.Animation.SlideTiming.Of(_sourcePage) is not { } timing)
        {
            return;
        }

        var ids = new Dictionary<uint, uint>(_shapes.Count);
        foreach ((Shape original, Shape clone) in _shapes)
        {
            if (original.HasId)
            {
                _ = ids.TryAdd(original.Id, clone.Id);
            }
        }

        PowerSharp.Animation.TimingMaintenance.CopyEffects(timing, _targetPage, ids, audio => _ = _importer?.Blobs.Import(audio));
    }

    /// <summary>Copies what is kept beside the model once the copy is in its tree: the image uses of preserved content, its place in the inventory, and what the listeners keep.</summary>
    public void CopyKeptState()
    {
        // The layouts of a copied master have the fonts that they had; one that comes to another master is checked when it is there.
        if (_sourcePage is not null && _targetPage is not null and not SlideLayout { Master: null })
        {
            SmartArtThemeFonts.OnMoved(Root, SmartArtThemeFonts.FontsOf(_sourcePage), _targetPage);
        }

        if (_importer is not null)
        {
            _importer.CopyKeptState(_nodes);
            return;
        }

        IReadOnlyList<IShapeCloneListener> listeners = _presentation.ShapeCloneListeners;
        foreach ((ModelNode source, ModelNode clone) in _nodes)
        {
            _ = _presentation.Images.CopyPreservedUsages(source, clone);
            if (_presentation.IsPreservedHolder(source))
            {
                _presentation.RegisterPreservedHolder(clone);
            }

            for (int i = 0; i < listeners.Count; i++)
            {
                listeners[i].OnNodeCloned(source, clone);
            }
        }

        for (int i = 0; i < listeners.Count; i++)
        {
            listeners[i].OnCompleted();
        }
    }

    // The relationship on the target page, or null to keep the identifier, which is right on the same page only.
    private string? MapRelationship(string id)
    {
        if (_importer is not null)
        {
            return _importer.MapRelationship(id);
        }

        foreach (IShapeCloneListener listener in _presentation.ShapeCloneListeners)
        {
            // A shape that moves keeps its content as it is, so only a listener that keeps the identifier can carry it.
            if (listener.MapRelationship(_sourcePage, _targetPage, id) is { } mapped && (!_isCheck || string.Equals(mapped, id, StringComparison.Ordinal)))
            {
                return mapped;
            }
        }

        if (!_isCheck && _sourcePage is not null && ReferenceEquals(_sourcePage, _targetPage))
        {
            return null;
        }

        throw BoundToPage(id);
    }

    private static InvalidOperationException BoundToPage(string relationshipId)
    {
        return new InvalidOperationException(
            "The shape cannot be carried to another page: it keeps content that refers to a part of its own page (relationship " + relationshipId
            + "), and nothing can create that reference on the target page. Clone or move it on its own page.");
    }

    private PartReference MapTarget(PartReference target)
    {
        return MapRelationship(target.RelationshipId) is { } id && !string.Equals(id, target.RelationshipId, StringComparison.Ordinal)
            ? new PartReference(id, target.RelationshipType, target.PartName, target.ContentType)
            : target;
    }

    private Shape Create(Shape source)
    {
        if (_isCheck && source is InkShape { IsNewPart: false } moved)
        {
            // The clone below gets a part of its own; a shape that moves keeps the one it has.
            _ = MapTarget(moved.Target);
        }

        return source switch
        {
            AutoShape => new AutoShape(),
            Connector => new Connector(),
            GroupShape => new GroupShape(),
            PictureFrame when source.GetType() == typeof(PictureFrame) => new PictureFrame(),
            Table table => new Table(table.GraphicDataUri),
            ZoomFrame or SummaryZoomFrame when _importer is not null => _importer.MapZoom((GraphicFrame)source),
            IDetachedCopy copy => copy.CopyContent(),
            // The relationships inside the diagram belong to its own parts, which are copied with them.
            SmartArtFrame smart => smart.Copy(_importer is null ? null : new TextCloneMap(null, _map.Target, _map.Image)),
            ChartFrame chart => _importer is null ? chart.CopyFrame(null, AddText) : ImportChart(chart, _importer),
            InkShape ink => ink.CloneInk(),
            InkActionsShape actions => new InkActionsShape(MapTarget(actions.Target), TextCloning.Remap(actions.Content, _map)),
            UnknownContentPart part => new UnknownContentPart(MapTarget(part.Target), TextCloning.Remap(part.Element, _map)),
            UnknownGraphicFrame frame => new UnknownGraphicFrame(frame.GraphicDataUri, TextCloning.Remap(frame.GraphicData, _map)) { ReadOnlyDiagram = _importer is null ? frame.ReadOnlyDiagram : null },
            UnknownShape unknown => new UnknownShape(TextCloning.Remap(unknown.Element, _map)),
            _ => throw new InvalidOperationException("The shape kind " + source.GetType().Name + " has no clone. Add it to ShapeCloner.Create."),
        };
    }

    private ChartFrame ImportChart(ChartFrame source, ShapeImporter importer)
    {
        ChartFrame copy = source.CopyFrame(new ChartCloner(new TextCloneMap(null, _map.Target, _map.Image), format => format.MapImages(importer.Images.Map, importer.Images.Map), AddText), AddText);

        // The workbook is read when it is needed, and the presentation that it comes from may be closed by then.
        if (copy.Chart.Data.ReadWorkbookBytes() is { } bytes)
        {
            copy.Chart.Data.LoadWorkbookSource(() => new MemoryStream(bytes, writable: false));
        }

        return copy;
    }

    // What every shape has, except the ID and the creation ID.
    private void CopyProperties(Shape source, Shape clone, bool onTemplate)
    {
        clone.Name = source.Name;
        clone.AltText = source.AltText;
        clone.AltTextTitle = source.AltTextTitle;
        clone.IsHidden = source.IsHidden;
        clone.DeclaredDecorative = source.DeclaredDecorative;
        clone.IsPhoto = source.IsPhoto;
        if (source.ExistingCustomData is { IsEmpty: false } customData)
        {
            clone.CreateCustomData(null).CopyFrom(customData, _importer is null ? null : _importer.MapPart);
        }

        clone.Locks = source.Locks;
        clone.CopyHyperlinksFrom(source, _map.Target);
        clone.DeclaredGeometry = source.DeclaredGeometry;
        clone.IsFromFile = source.IsFromFile;

        // An imported zoom, or the picture that stands for it, is written from the model, which gives it a new block with a fallback that leads to the slide of this presentation.
        clone.AlternateContent = _importer is not null && source is ZoomFrame or SummaryZoomFrame ? null : source.AlternateContent;
        clone.Placeholder = onTemplate ? null : source.Placeholder;
        clone.IsUserDrawn = source.IsUserDrawn || onTemplate;
        if (source.BlackWhiteModeToken is { } token)
        {
            clone.SetBlackWhiteModeFromToken(token);
        }

        if (source is GroupShape group)
        {
            ((GroupShape)clone).DeclaredGroupTransform = group.DeclaredGroupTransform;
        }
        else
        {
            clone.DeclaredTransform = source.DeclaredTransform;
        }
    }

    // What the kind has.
    private void CopyContent(Shape source, Shape clone)
    {
        switch (source)
        {
            case AutoShape from:
                var shape = (AutoShape)clone;
                shape.IsTextBox = from.IsTextBox;
                shape.UseBackgroundFill = from.UseBackgroundFill;
                CopyFormat(from.FormatOrNull, shape, static owner => ((AutoShape)owner).Format);
                shape.Style = CopyStyle(from.Style);
                CopyText(from, shape);
                break;
            case Connector from:
                CopyFormat(from.FormatOrNull, clone, static owner => ((Connector)owner).Format);
                ((Connector)clone).Style = CopyStyle(from.Style);
                break;
            case GroupShape { FormatOrNull: { } format }:
                GroupFormat groupFormat = ((GroupShape)clone).Format;
                groupFormat.CopyStateFrom(format);
                TextCloning.RemapPreserved(groupFormat, _map);
                _nodes.Add((format, groupFormat));
                break;
            case PictureFrame from:
                var picture = (PictureFrame)clone;
                picture.Fill = _importer is null ? from.Fill : (PictureFill)_importer.Images.Map(from.Fill);
                picture.PreferRelativeResize = from.PreferRelativeResize;
                if (EffectiveFrameResolver.Default.Extent.Resolve(from).Source == SourceLevel.BuiltInDefault)
                {
                    // Only then is it the size that was measured, and not the one of the transform.
                    picture.FrameExtent = from.FrameExtent;
                }

                CopyFormat(from.FormatOrNull, picture, static owner => ((PictureFrame)owner).Format);
                picture.Style = CopyStyle(from.Style);
                break;
            case Table from:
                CopyTable(from, (Table)clone);
                break;
            case ZoomFrame { FormatOrNull: { } frameFormat } when clone is ZoomFrame:
                // The frame copied the format with its options.
                ShapeFormat copied = ((ZoomFrame)clone).FrameFormat;
                TextCloning.RemapPreserved(copied, _map);
                _nodes.Add((frameFormat, copied));
                break;
            default:
                break;
        }
    }

    private void CopyFormat(ShapeFormat? source, Shape clone, Func<Shape, ShapeFormat> getFormat)
    {
        if (source is null)
        {
            return;
        }

        ShapeFormat format = getFormat(clone);
        format.CopyStateFrom(source);
        TextCloning.RemapPreserved(format, _map);
        _nodes.Add((source, format));
    }

    private ShapeStyleReference? CopyStyle(ShapeStyleReference? source)
    {
        if (source is null)
        {
            return null;
        }

        ShapeStyleReference style = source.Copy();
        TextCloning.RemapPreserved(style, _map);
        _nodes.Add((source, style));
        return style;
    }

    private void CopyTable(Table source, Table clone)
    {
        clone.Options = source.Options;
        clone.Background = source.Background is { } background && _importer is not null ? _importer.Images.Map(background) : source.Background;
        clone.Effects = _importer is null ? source.Effects : _importer.Images.Map(source.Effects);
        clone.LoadStyle(_importer is null ? source.Style : _importer.MapStyle(source.Style));
        int first = _nodes.Count;
        foreach (TableColumn column in source.Columns)
        {
            var copy = new TableColumn(column.Width) { ColumnId = column.ColumnId };
            clone.Columns.AttachLastForRead(copy);
            CopyNode(column, copy);
        }

        foreach (TableRow row in source.Rows)
        {
            var copy = new TableRow(row.Height, row.CellList.Count) { RowId = row.RowId };
            clone.Rows.AttachLastForRead(copy);
            for (int i = 0; i < row.CellList.Count; i++)
            {
                CopyCell(row.CellList[i], copy.CellList[i]);
            }

            CopyNode(row, copy);
        }

        if (TablePreservation.TryGet(source, out TablePreservation? kept))
        {
            CopyTableElements(kept, clone, first);
        }

        if (!source.IsLayoutDirty)
        {
            clone.MarkLayoutClean();
        }
    }

    private void CopyCell(TableCell source, TableCell clone)
    {
        clone.CellId = source.CellId;
        _ = clone.SetMergeState(source.MergeState);

        // The payloads first: a text body that is set replaces the one that is kept as XML.
        CopyNode(source, clone);
        if (source.FormatOrNull is { } format)
        {
            clone.Format.CopyDeclaredFrom(format);
            if (_importer is not null)
            {
                clone.Format.MapImages(_importer.Images.Map);
            }

            CellPropertiesMapping.CopyDetails(format, clone.Format);
            CopyNode(format, clone.Format);
        }

        CopyText(source, clone);
    }

    // The elements of the table that are no nodes of the model: a:graphicData, a:tbl, a:tblPr with the table style, and a:tblGrid.
    private void CopyTableElements(TablePreservation source, Table clone, int firstNode)
    {
        var copy = TablePreservation.CreateFor(clone);
        copy.HasTableElement = source.HasTableElement;
        copy.HasProperties = source.HasProperties;
        copy.HasGrid = source.HasGrid;
        copy.DeclaredOptions = source.DeclaredOptions;
        copy.ReadBackground = source.ReadBackground;
        copy.ReadEffects = source.ReadEffects;
        copy.ReadGridWidth = source.ReadGridWidth;
        copy.BackgroundDetails = source.BackgroundDetails;
        copy.EffectDetails = source.EffectDetails;
        for (int i = 0; i < source.Nodes.Length; i++)
        {
            CopyNode(source.Nodes[i], copy.Nodes[i]);
        }

        for (int i = firstNode; i < _nodes.Count; i++)
        {
            (ModelNode from, ModelNode to) = _nodes[i];
            if (source.ExtensionLists.TryGetValue(from, out ExtensionListLayout? layout))
            {
                copy.SetExtensionList(to, layout);
            }

            if (from is TableCell cell)
            {
                copy.SetExplicitMergeDefaults((TableCell)to, source.GetExplicitMergeDefaults(cell));
            }
        }
    }

    private void CopyNode(ModelNode source, ModelNode clone)
    {
        TextCloning.CopyPreserved(source, clone, _map);
        _nodes.Add((source, clone));
    }

    private void CopyText(ITextBodyOwner source, ITextBodyOwner clone)
    {
        if (source.TextBody is not { } body)
        {
            return;
        }

        TextBody copy = body.Clone(_map);
        clone.SetTextBody(copy);
        AddText(body, copy);
    }

    // TextBody.Clone copied the nodes with their payloads; they are listed here pair by pair.
    private void AddText(TextBody source, TextBody clone)
    {
        _nodes.Add((source, clone));
        _nodes.Add((source.Properties, clone.Properties));
        _nodes.Add((source.ListStyle, clone.ListStyle));
        AddParagraphProperties(source.ListStyle.DefaultLevel, clone.ListStyle.DefaultLevel);
        for (int level = 0; level <= 8; level++)
        {
            AddParagraphProperties(source.ListStyle.GetLevel(level), clone.ListStyle.GetLevel(level));
        }

        for (int i = 0; i < source.Paragraphs.Count; i++)
        {
            Paragraph from = source.Paragraphs[i];
            Paragraph to = clone.Paragraphs[i];
            _nodes.Add((from, to));
            AddParagraphProperties(from.Properties, to.Properties);
            for (int j = 0; j < from.Items.Count; j++)
            {
                AddItem(from.Items[j], to.Items[j]);
            }

            _nodes.Add((from.EndProperties, to.EndProperties));
        }
    }

    private void AddItem(InlineItem source, InlineItem clone)
    {
        _nodes.Add((source, clone));
        switch (source, clone)
        {
            case (Run from, Run to):
                _nodes.Add((from.Properties, to.Properties));
                break;
            case (LineBreak from, LineBreak to):
                _nodes.Add((from.Properties, to.Properties));
                break;
            case (TextField from, TextField to):
                _nodes.Add((from.Properties, to.Properties));
                AddParagraphProperties(from.ParagraphProperties, to.ParagraphProperties);
                break;
            default:
                break;
        }
    }

    private void AddParagraphProperties(ParagraphProperties? source, ParagraphProperties? clone)
    {
        if (source is not null && clone is not null)
        {
            _nodes.Add((source, clone));
            // Only when they exist: reading them would create them on the source, which a copy must not change.
            if (source.DefaultRunPropertiesOrNull is { } defaultRunProperties)
            {
                _nodes.Add((defaultRunProperties, clone.DefaultRunProperties));
            }
        }
    }
}
