// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Turns the drawing of a slide, master, notes page or handout into shapes (FR-PPT-130 to FR-PPT-156, T22.08.01). Each shape goes through the
/// mappers of this namespace and then to the <see cref="IPptShapeSink"/>, which adds text, placeholders, actions and animation.
/// </summary>
/// <param name="group">The drawing group of the document.</param>
internal sealed class DrawingReader(DrawingGroup group)
{
    private readonly ShapeKindMapper _kinds = new(group);

    /// <summary>Gets the mapper of the DrawingML that PowerPoint keeps for shapes, or <see langword="null"/> to read the binary shapes only.</summary>
    internal ShapeRoundTripMapper? RoundTrip { get; init; }

    /// <summary>Finds the first child of a type.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="container">The container.</param>
    /// <param name="type">The type.</param>
    /// <returns>The child, or <see langword="null"/>.</returns>
    internal static RecordEntry? Find(RecordReader reader, in RecordEntry container, RecordType type)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)type)
            {
                return child;
            }
        }

        return null;
    }

    /// <summary>Reads the drawing of a page into the shape tree of the page.</summary>
    /// <param name="reader">The reader of the container of the page.</param>
    /// <param name="container">The container of the page, its <c>DrawingContainer</c> or the <c>OfficeArtDgContainer</c> in it.</param>
    /// <param name="page">The page; its tree has no shapes yet.</param>
    /// <param name="sink">Receives the shapes.</param>
    /// <returns>The fill of the background shape and the header of the drawing.</returns>
    /// <exception cref="ResourceLimitExceededException">The drawing has more shapes or deeper groups than the limits allow.</exception>
    internal DrawingResult Read(RecordReader reader, in RecordEntry container, SlideBase page, IPptShapeSink sink)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sink);
        RecordEntry? found = container;
        if (found is { } outer && outer.Header.Type is not ((ushort)RecordType.Drawing or (ushort)RecordType.OfficeArtDgContainer))
        {
            found = Find(reader, outer, RecordType.Drawing);
        }

        if (found is { } drawing && drawing.Header.Type == (ushort)RecordType.Drawing)
        {
            found = Find(reader, drawing, RecordType.OfficeArtDgContainer);
        }

        return found is RecordEntry office ? new Page(this, reader, page, sink).Read(office) : default;
    }

    // The state of one drawing.
    private sealed class Page(DrawingReader owner, RecordReader reader, SlideBase page, IPptShapeSink sink)
    {
        private readonly Dictionary<uint, Shape> _shapes = [];
        private readonly List<(Shape Shape, uint Id)> _originalIds = [];
        private SlideBackground? _background;
        private readonly ShapeTree _tree = page.Shapes;
        private int _count;

        private DrawingGroup Group => owner._kinds.Group;

        private DiagnosticsReporter Reporter => Group.Sources.Reporter;

        internal DrawingResult Read(in RecordEntry drawing)
        {
            DrawingHeader? header = null;
            Fill? background = null;
            bool hasPatriarch = false;
            var solvers = new List<RecordEntry>();
            _tree.IsIdAssignmentDeferred = true;
            try
            {
                foreach (RecordEntry record in reader.Children(drawing))
                {
                    switch ((RecordType)record.Header.Type)
                    {
                        case RecordType.OfficeArtFDG:
                            header ??= ReadHeader(record);
                            break;
                        case RecordType.OfficeArtSpgrContainer when !hasPatriarch:
                            hasPatriarch = true;
                            ReadGroup(record, _tree.Shapes, _tree, 0);
                            break;
                        case RecordType.OfficeArtSpgrContainer:
                            // Groups beside the patriarch are the shapes that were deleted ([MS-ODRAW] 2.2.13).
                            break;
                        case RecordType.OfficeArtSpContainer:
                            background ??= ReadBackground(record);
                            break;
                        case RecordType.OfficeArtSolverContainer:
                            solvers.Add(record);
                            break;
                        default:
                            PreservedRecords.Add(_tree, reader, record);
                            break;
                    }
                }
            }
            finally
            {
                _tree.IsIdAssignmentDeferred = false;
            }

            if (owner.RoundTrip is not null)
            {
                ShapeRoundTripMapper.RestoreIds(_originalIds, _tree);
            }

            foreach (RenumberedShape repaired in DuplicateIdRepair.Repair(_tree, []))
            {
                Report(repaired);
            }

            foreach (RecordEntry solver in solvers)
            {
                ConnectorMapper.Apply(reader, solver, _shapes, _tree, Reporter);
            }

            return new DrawingResult(background, header) { RoundTripBackground = _background, Shapes = _shapes };
        }

        private DrawingHeader? ReadHeader(in RecordEntry record)
        {
            return reader.TryGetBody(record, 2 * sizeof(uint), out ReadOnlySequence<byte> body)
                ? new DrawingHeader(record.Header.Instance, DocumentReports.ReadUInt32(body, 0), DocumentReports.ReadUInt32(body, sizeof(uint)))
                : null;
        }

        // The background is not a shape of the tree. A second shape beside the patriarch is a deleted one.
        private Fill? ReadBackground(in RecordEntry record)
        {
            if (OfficeArtShape.Read(reader, record, Reporter) is not { } shape || !shape.Is(OfficeArtShapeFlags.Background) || shape.Is(OfficeArtShapeFlags.Deleted))
            {
                return null;
            }

            _background ??= owner.RoundTrip?.ReadBackground(shape);
            return FillMapper.Map(new ShapeFormatContext(shape.Properties, shape.ShapeType, false, Group.Blips, Reporter)).Fill;
        }

        // The first shape of a group container is the group itself.
        private void ReadGroup(in RecordEntry container, ShapeCollection shapes, ModelNode owningNode, int depth)
        {
            PptLimits limits = Group.Sources.Limits;
            PptLimits.Require(Reporter, PptLimits.GroupDepthId, limits.MaxGroupDepth, depth, new DiagnosticLocation(RecordReader.DefaultPartName, container.Offset));
            bool isFirst = true;
            foreach (RecordEntry record in reader.Children(container))
            {
                switch ((RecordType)record.Header.Type)
                {
                    case RecordType.OfficeArtSpContainer when isFirst:
                        isFirst = false;
                        break;
                    case RecordType.OfficeArtSpContainer:
                        if (OfficeArtShape.Read(reader, record, Reporter) is { } shape && !IsDropped(shape))
                        {
                            _ = Add(shape, shapes, depth, null);
                        }

                        break;
                    case RecordType.OfficeArtSpgrContainer:
                        isFirst = false;
                        if (Find(reader, record, RecordType.OfficeArtSpContainer) is { } own
                            && OfficeArtShape.Read(reader, own, Reporter) is { } parent
                            && !IsDropped(parent)
                            && Add(parent, shapes, depth, record) is GroupShape made)
                        {
                            ReadGroup(record, made.Shapes, made, depth + 1);
                        }

                        break;
                    default:
                        PreservedRecords.Add(owningNode, reader, record);
                        break;
                }
            }
        }

        private static bool IsDropped(OfficeArtShape shape)
        {
            return shape.Is(OfficeArtShapeFlags.Deleted) || shape.Is(OfficeArtShapeFlags.Background) || shape.Is(OfficeArtShapeFlags.Patriarch);
        }

        private Shape? Add(OfficeArtShape source, ShapeCollection shapes, int depth, RecordEntry? groupContainer)
        {
            bool isGroup = groupContainer is not null;
            PptLimits limits = Group.Sources.Limits;
            PptLimits.Require(Reporter, PptLimits.ShapesPerDrawingId, limits.MaxShapesPerDrawing, ++_count, new DiagnosticLocation(RecordReader.DefaultPartName, source.Container.Offset));
            var contents = PptClientData.Read(reader, source.ClientData);
            if (!sink.Accepts(reader, source, contents))
            {
                return null;
            }

            Shape? shape = owner._kinds.Create(reader, source, contents, page, depth > 0, isGroup);
            if (shape is null)
            {
                return null;
            }

            uint? originalId = ShapeRoundTripMapper.ReadId(reader, contents.RoundTrip);
            Shape? modern = owner.RoundTrip?.Read(source, shape);
            TableGroupReader? grid = groupContainer is { } cells && TableGroupReader.IsTable(source)
                ? TableGroupReader.Read(reader, cells, source, depth > 0, limits, Reporter)
                : null;
            Table? named = null;
            bool isRefused = false;
            if (grid is not null && modern is Table known && !grid.Agrees(reader, known))
            {
                DocumentReports.Report(Reporter, DiagnosticDescriptors.RoundTripRecordOrMetroBlobChecksum, source.Container.Offset, "metroBlob");
                named = known;
                modern = null;
                isRefused = true;
            }

            shape = modern is null && grid is not null ? grid.CreateTable() : shape;
            if (modern is not null)
            {
                uint own = modern.Id;
                SetId(source, modern);
                shapes.Add(modern);
                if (owner.RoundTrip!.Matches(source, Group.Blips, contents.IsPlaceholder, modern, page)
                    && (grid is null || modern is not Table styled || grid.HasFills(styled, page, Group.Blips, Reporter)))
                {
                    shape = modern;
                    owner.RoundTrip.Accept(modern);
                    originalId = own == 0 ? originalId : own;
                }
                else
                {
                    _ = shapes.Remove(modern);
                    named = modern as Table;
                    shape = grid?.CreateTable() ?? shape;
                    modern = null;
                    isRefused = true;
                }
            }

            if (modern is null)
            {
                SetId(source, shape);
                shapes.Add(shape);
                owner._kinds.Complete(reader, source, contents, shape);
                if (isRefused)
                {
                    owner.RoundTrip!.Refuse(shape);
                }
            }
            else
            {
                ShapeKindMapper.Preserve(reader, source, contents, shape);
            }

            if (source.ShapeId != 0)
            {
                _ = _shapes.TryAdd(source.ShapeId, shape);
            }

            if (originalId is { } original)
            {
                _originalIds.Add((shape, original));
            }

            RecordEntry? textbox = source.ClientTextbox;
            RecordEntry? textData = source.ClientData;
            if (modern is not (null or GroupShape) && groupContainer is { } group && FindText(group) is { } text)
            {
                (textbox, textData) = (text.ClientTextbox, text.ClientData);
            }

            uint? master = source.Is(OfficeArtShapeFlags.HaveMaster) && source.Properties.TryGet(PropertyIds.MasterShape, out uint id) ? id : null;
            sink.OnShape(new PptShapeContext(shape, source.ShapeId, source.ShapeType, master, reader, textbox, source.ClientData, contents, source.Properties)
            {
                TextData = textData,
                IsRoundTrip = modern is not null,
            });
            if (grid is not null && shape is Table table)
            {
                ReadCells(grid, table, modern is not null);
                if (named is not null)
                {
                    _ = TableStyleBinder.Bind(table, named);
                }
            }

            return shape;
        }

        private void ReadCells(TableGroupReader grid, Table table, bool isRoundTrip)
        {
            foreach ((OfficeArtShape source, TableCell cell) in grid.Pair(table))
            {
                if (!isRoundTrip)
                {
                    owner._kinds.CompleteCell(source, cell);
                }

                sink.OnCell(reader, source, cell, isRoundTrip);
            }

            if (!isRoundTrip)
            {
                TableBorderMapper.Apply(grid, table, Group.Blips, Reporter);
            }
        }

        // The shape with the text in a group that stands for one shape.
        private OfficeArtShape? FindText(in RecordEntry group)
        {
            foreach (RecordEntry record in reader.Children(group))
            {
                if (record.Header.Type == (ushort)RecordType.OfficeArtSpContainer
                    && OfficeArtShape.Read(reader, record, Reporter) is { ClientTextbox: not null } shape
                    && !IsDropped(shape))
                {
                    return shape;
                }
            }

            return null;
        }

        private static void SetId(OfficeArtShape source, Shape shape)
        {
            if (source.ShapeId != 0)
            {
                shape.SetIdFromFile(source.ShapeId);
            }
        }

        private void Report(RenumberedShape shape)
        {
            if (!Reporter.IsEnabled(DiagnosticDescriptors.DuplicateShapeIDRepaired))
            {
                return;
            }

            string newId = MessageText.Invariant(shape.NewId);
            Reporter.Report(
                DiagnosticDescriptors.DuplicateShapeIDRepaired,
                new DiagnosticLocation(RecordReader.DefaultPartName),
                [
                    new KeyValuePair<string, string>("part", RecordReader.DefaultPartName),
                    new KeyValuePair<string, string>("oldId", MessageText.Invariant(shape.OldId)),
                    new KeyValuePair<string, string>("newId", newId),
                    new KeyValuePair<string, string>("name", MessageText.Sanitize(shape.Name)),
                ],
                newId);
        }
    }
}
