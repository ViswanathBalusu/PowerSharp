// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using ChildResult = PowerSharp.Formats.Pptx.SmartArt.DiagramContentReader.ChildResult;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads <c>dgm:dataModel</c> into the raw data model (SR-SMA-020 to SR-SMA-031). It repairs nothing: broken references, repeated IDs and unknown types stay as they are.
/// </summary>
internal sealed class DataModelReader
{
    internal const string Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    private readonly DiagramContentReader _content;
    private readonly SmartArtDataModel _model;
    private readonly int _maxItems;
    private readonly long _maxNodes;
    private int _items;
    private int _nodes;
    private bool _hasBackground;
    private bool _hasWhole;
    private bool _hasExtensions;

    private DataModelReader(DiagramContentReader content, SmartArtDataModel model)
    {
        _content = content;
        _model = model;
        _maxItems = content.Context.Scope.Limits.SmartArtMaxPoints;
        _maxNodes = content.Context.Scope.Limits.MaxSmartArtNodes;
    }

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The reader.</param>
    /// <param name="model">The empty model to fill.</param>
    /// <returns>The limit that the part exceeds, after which the model is incomplete, or <see langword="null"/>.</returns>
    public static DiagramLimit? Read(DiagramContentReader content, SmartArtDataModel model)
    {
        var reader = new DataModelReader(content, model);
        content.ReadElement(model, static (_, _) => false, reader.ReadChild);
        return reader._items > reader._maxItems ? new DiagramLimit(nameof(ResourceLimits.SmartArtMaxPoints), reader._maxItems)
            : reader._nodes > reader._maxNodes ? new DiagramLimit(nameof(ResourceLimits.MaxSmartArtNodes), reader._maxNodes)
            : null;
    }

    private ChildResult ReadChild(string namespaceUri, string name)
    {
        if (namespaceUri != Dgm)
        {
            return ChildResult.Unread;
        }

        switch (name)
        {
            case "ptLst" when !_model.PointList.IsDeclared:
                _model.PointList.IsDeclared = true;
                _content.ReadElement(_model.PointList, static (_, _) => false, ReadPoint);
                return ChildResult.Read;
            case "cxnLst" when !_model.ConnectionList.IsDeclared:
                _model.ConnectionList.IsDeclared = true;
                _content.ReadElement(_model.ConnectionList, static (_, _) => false, ReadConnection);
                return ChildResult.Read;
            case "bg" when !_hasBackground:
                _hasBackground = _model.Background.IsAreaDeclared = true;
                ReadFormat(_model.Background.Area);
                return ChildResult.Read;
            case "whole" when !_hasWhole:
                _hasWhole = _model.Background.IsWholeDeclared = true;
                ReadFormat(_model.Background.Whole);
                return ChildResult.Read;
            case "extLst" when !_hasExtensions:
                _hasExtensions = true;
                _model.ExtensionLayout = DataModelExtensions.Handler.Read(_content.Context, _content.Reader, _content.Recorder, Dgm, "dataModel", _model, PptxNames.DrawingMl);
                return ChildResult.Uncounted;
            default:
                return ChildResult.Unread;
        }
    }

    // Fill, effects and line are the same elements as in a:CT_ShapeProperties, so its mapping reads them.
    private void ReadFormat(ShapeFormat target)
    {
        SmartArtShapeProperties read = _content.ReadShapeProperties();
        target.CopyStateFrom(read.Format);
        if (read.PreservedOrNull is { } kept)
        {
            foreach (PreservedPayload payload in kept)
            {
                target.Preserved.Add(payload);
            }
        }
    }

    private ChildResult ReadPoint(string namespaceUri, string name)
    {
        if (namespaceUri != Dgm || name != "pt")
        {
            return ChildResult.Unread;
        }

        if (IsFull())
        {
            return ChildResult.Uncounted;
        }

        DiagramAttributes values = _content.GetAttributes();
        var point = new SmartArtPoint(values.RequiredString("modelId"), values.String("type")) { ConnectionId = values.String("cxnId") };
        bool hasExtensions = false;
        _content.ReadElement(point, values.IsRead, (childNamespace, child) =>
        {
            switch (child)
            {
                case "prSet" when childNamespace == Dgm && point.PropertySet is null:
                    point.PropertySet = PropertySetReader.Read(_content);
                    return ChildResult.Read;
                case "spPr" when childNamespace == Dgm && point.ShapeProperties is null:
                    point.ShapeProperties = _content.ReadShapeProperties();
                    return ChildResult.Read;
                case "t" when childNamespace == Dgm && point.TextBody is null:
                    point.SetTextBody(_content.ReadText(out TextBodyReadResult details));
                    point.TextDetails = details;
                    return ChildResult.Read;
                case "extLst" when childNamespace == Dgm && !hasExtensions:
                    hasExtensions = true;
                    _content.ReadExtensions(point, Dgm, "pt");
                    return ChildResult.Uncounted;
                default:
                    return ChildResult.Unread;
            }
        });
        if (point.Type is PointType.Node or PointType.Assistant)
        {
            _nodes++;
        }

        _model.PointList.Items.AttachLastForRead(point);
        return ChildResult.Read;
    }

    private ChildResult ReadConnection(string namespaceUri, string name)
    {
        if (namespaceUri != Dgm || name != "cxn")
        {
            return ChildResult.Unread;
        }

        if (IsFull())
        {
            return ChildResult.Uncounted;
        }

        DiagramAttributes values = _content.GetAttributes();
        var connection = new SmartArtConnection(
            values.RequiredString("modelId"),
            values.String("type"),
            values.RequiredString("srcId"),
            values.RequiredString("destId"),
            values.RequiredUnsigned("srcOrd"),
            values.RequiredUnsigned("destOrd"))
        {
            ParentTransitionId = values.String("parTransId"),
            SiblingTransitionId = values.String("sibTransId"),
            PresentationId = values.String("presId"),
        };
        if (!_content.IsBare(values.IsRead))
        {
            ReadConnectionContent(connection, values);
        }

        _model.ConnectionList.Items.AttachLastForRead(connection);
        return ChildResult.Read;
    }

    private void ReadConnectionContent(SmartArtConnection connection, DiagramAttributes values)
    {
        bool hasExtensions = false;
        _content.ReadElement(connection, values.IsRead, (childNamespace, child) =>
        {
            if (hasExtensions || childNamespace != Dgm || child != "extLst")
            {
                return ChildResult.Unread;
            }

            hasExtensions = true;
            _content.ReadExtensions(connection, Dgm, "cxn");
            return ChildResult.Uncounted;
        });
    }

    // Behind a limit nothing is read any more: the caller discards the model.
    private bool IsFull()
    {
        return ++_items > _maxItems || _nodes > _maxNodes;
    }
}

/// <summary>A limit that a diagram exceeds.</summary>
/// <param name="Name">The name of the limit.</param>
/// <param name="Value">Its value.</param>
internal sealed record DiagramLimit(string Name, long Value);
