// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Writes <c>dgm:dataModel</c>, the root of the data part (SR-SMA-020 to SR-SMA-034). A model that was read is written in its order, with what was added behind it; attributes at their default are written only when
/// the file declared them. Formatting and text go through the writers of chapters 10 and 11.
/// </summary>
internal sealed class DataModelWriter
{
    private const string Prefix = "dgm";
    private const string DspPrefix = "dsp";
    private const string A = "a";

    private static readonly PptxAttributeOrder s_pointOrder = new("modelId", "type", "cxnId");
    private static readonly PptxAttributeOrder s_connectionOrder = new("modelId", "type", "srcId", "destId", "srcOrd", "destOrd", "parTransId", "sibTransId", "presId");
    private static readonly PptxAttributeOrder s_propertySetOrder = new(
        "presAssocID", "presName", "presStyleLbl", "presStyleIdx", "presStyleCnt", "loTypeId", "loCatId", "qsTypeId", "qsCatId", "csTypeId", "csCatId", "coherent3DOff", "phldrT", "phldr", "custAng", "custFlipVert",
        "custFlipHor", "custSzX", "custSzY", "custScaleX", "custScaleY", "custT", "custLinFactX", "custLinFactY", "custLinFactNeighborX", "custLinFactNeighborY", "custRadScaleRad", "custRadScaleInc");

    private static readonly PptxAttributeOrder s_formatOrder = new("bwMode");
    private static readonly PptxAttributeOrder s_valueOrder = new("val");

    private readonly SmartArtDataModel _model;
    private readonly PptxXmlWriter _writer;
    private readonly DiagramContentWriter _content;
    private readonly SmartArtDrawingLink? _link;
    private readonly bool _isCanonical;

    private DataModelWriter(SmartArtDataModel model, PptxXmlWriter writer, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks, SmartArtDrawingLink? link, bool isCanonical)
    {
        _model = model;
        _writer = writer;
        _link = link;
        _isCanonical = isCanonical;
        _content = new DiagramContentWriter(writer, images, hyperlinks, Prefix, DataModelReader.Dgm);
    }

    /// <summary>Writes the part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="model">The data model.</param>
    /// <param name="images">Makes the image relationships of the part.</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships of the part.</param>
    /// <param name="link">The link to the drawing part that is written with this part, or <see langword="null"/> without one (SR-SMA-122).</param>
    public static void Write(PptxXmlWriter writer, SmartArtDataModel model, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks, SmartArtDrawingLink? link)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        new DataModelWriter(model, writer, images, hyperlinks, link, isCanonical: false).Write();
    }

    /// <summary>
    /// Gets a hash of what the model writes. Models with the same content have the same hash, whatever edits led to them, and so has a copy, which has no read details of its texts. It is compared within one
    /// process only.
    /// </summary>
    /// <param name="model">The data model.</param>
    /// <param name="limits">The limits of the operation.</param>
    /// <returns>The hash.</returns>
    public static UInt128 GetContentHash(SmartArtDataModel model, ResourceLimits limits)
    {
        using var output = new MemoryStream();
        using (var scope = new OperationScope(limits, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/canonical.xml"))
        {
            new DataModelWriter(model, writer, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, model.DrawingLink, isCanonical: true).Write();
            writer.Complete();
        }

        return XxHash128.HashToUInt128(output.GetBuffer().AsSpan(0, (int)output.Length));
    }

    private void Write()
    {
        var namespaces = new NamespaceOrder(Prefix, DataModelReader.Dgm);
        _ = namespaces.UseKnown(A);
        if (_link is not null)
        {
            _ = namespaces.Use(DspPrefix, DataModelExtensions.Dsp);
        }

        Prepare(namespaces);
        _content.Emitter.StartRoot(_writer, "dataModel", namespaces);
        List<PreservedPayload> own = _content.WriteAttributes(_model);
        var children = new PreservedChildWriter(_content.Services, own);
        (IEnumerable<SmartArtPoint> points, IEnumerable<SmartArtConnection> connections) = GetOrder();
        DiagramContentWriter.WriteChild(children, () => WriteList("ptLst", _model.PointList, points, WritePoint));
        if (_model.ConnectionList.IsDeclared || _model.Connections.Count > 0)
        {
            DiagramContentWriter.WriteChild(children, () => WriteList("cxnLst", _model.ConnectionList, connections, WriteConnection));
        }

        WriteFormat(children, "bg", _model.Background.Area, _model.Background.IsAreaDeclared);
        WriteFormat(children, "whole", _model.Background.Whole, _model.Background.IsWholeDeclared);
        children.Before(0, counting: true);
        _ = DataModelExtensions.Handler.Write(_writer, Prefix, DataModelReader.Dgm, "dataModel", new DataModelExtensions.Owner(_link), own, _model.ExtensionLayout, _content.WritePayload, A);
        children.Finish();
        _writer.EndElement();
    }

    // SR-SMA-033 and SR-SMA-034. New points and connections are behind the others already; only a model that no file has gets the order of the node tree, wherever its nodes were inserted.
    private (IEnumerable<SmartArtPoint> Points, IEnumerable<SmartArtConnection> Connections) GetOrder()
    {
        if (_model.PointList.IsDeclared || _model.Tree.Document is not { } document)
        {
            return (_model.PointList.Items, _model.ConnectionList.Items);
        }

        var points = new OrderedSet<SmartArtPoint> { document.Point };
        var connections = new OrderedSet<SmartArtConnection>();
        foreach (SmartArtNode node in _model.Tree.All)
        {
            _ = points.Add(node.Point);
            if (_model.Tree.Find(node)?.Connection is not { } connection)
            {
                continue;
            }

            _ = connections.Add(connection);
            if (connection.ParentTransition is { } parentTransition)
            {
                _ = points.Add(parentTransition);
            }

            if (connection.SiblingTransition is { } siblingTransition)
            {
                _ = points.Add(siblingTransition);
            }
        }

        // The rest is the presentation tree, in the order it was built.
        foreach (SmartArtPoint point in _model.PointList.Items)
        {
            _ = points.Add(point);
        }

        foreach (SmartArtConnection connection in _model.ConnectionList.Items)
        {
            _ = connections.Add(connection);
        }

        return (points, connections);
    }

    // Everything that the root must declare is known before it is written.
    private void Prepare(NamespaceOrder namespaces)
    {
        _content.Plan(_model);
        _content.Plan(_model.PointList);
        _content.Plan(_model.ConnectionList);
        foreach (SmartArtPoint point in _model.PointList.Items)
        {
            _content.Plan(point);
            if (point.PropertySet is { } set)
            {
                _content.Plan(set);
                _content.Plan(set.Style);
                _content.Plan(set.LayoutVariables);
                foreach (PointLayoutVariable variable in set.LayoutVariables?.Variables ?? [])
                {
                    _content.Plan(variable);
                }
            }

            if (point.ShapeProperties is { } properties)
            {
                _content.PrepareShape(namespaces, point, properties);
            }

            if (point.TextBody is { } text)
            {
                _content.PrepareText(namespaces, text);
            }
        }

        foreach (SmartArtConnection connection in _model.ConnectionList.Items)
        {
            _content.Plan(connection);
        }

        _content.PrepareFormat(namespaces, _model.Background.Area, _model.Background.Area);
        _content.PrepareFormat(namespaces, _model.Background.Whole, _model.Background.Whole);
    }

    private void WriteList<T>(string name, DataModelList<T> list, IEnumerable<T> items, Action<T> write)
        where T : ModelNode
    {
        _writer.StartElement(Prefix, name);
        List<PreservedPayload> own = _content.WriteAttributes(list);
        var children = new PreservedChildWriter(_content.Services, own);
        foreach (T item in items)
        {
            children.Before(0, counting: true);
            write(item);
            children.After(counting: true);
        }

        children.Finish();
        _writer.EndElement();
    }

    private void WritePoint(SmartArtPoint point)
    {
        _writer.StartElement(Prefix, "pt", s_pointOrder);
        _writer.WriteAttribute("modelId", point.ModelId);
        WriteString("type", point.TypeToken);
        WriteString("cxnId", point.ConnectionId);
        List<PreservedPayload> own = _content.WriteAttributes(point);
        var children = new PreservedChildWriter(_content.Services, own);
        if (point.PropertySet is { } set)
        {
            DiagramContentWriter.WriteChild(children, () => WritePropertySet(set));
        }

        if (point.ShapeProperties is not null)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteShapeProperties("spPr", point));
        }

        if (point.TextBody is { } text)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteText("t", text, _isCanonical ? null : point.TextDetails));
        }

        children.Before(0, counting: true);
        _content.WriteExtensions("pt", point, own);
        children.Finish();
        _writer.EndElement();
    }

    private void WriteConnection(SmartArtConnection connection)
    {
        _writer.StartElement(Prefix, "cxn", s_connectionOrder);
        _writer.WriteAttribute("modelId", connection.ModelId);
        WriteString("type", connection.TypeToken);
        _writer.WriteAttribute("srcId", connection.SourceId);
        _writer.WriteAttribute("destId", connection.DestinationId);
        _writer.WriteInt64("srcOrd", connection.SourceOrder);
        _writer.WriteInt64("destOrd", connection.DestinationOrder);
        WriteString("parTransId", connection.ParentTransitionId);
        WriteString("sibTransId", connection.SiblingTransitionId);
        WriteString("presId", connection.PresentationId);
        List<PreservedPayload> own = _content.WriteAttributes(connection);
        var children = new PreservedChildWriter(_content.Services, own);
        children.Before(0, counting: true);
        _content.WriteExtensions("cxn", connection, own);
        children.Finish();
        _writer.EndElement();
    }

    private void WritePropertySet(PointPropertySet set)
    {
        _writer.StartElement(Prefix, "prSet", s_propertySetOrder);
        WriteString("presAssocID", set.PresentationAssociationId);
        WriteString("presName", set.PresentationName);
        WriteString("presStyleLbl", set.StyleLabel);
        WriteInteger("presStyleIdx", set.StyleIndex);
        WriteInteger("presStyleCnt", set.StyleCount);
        WriteString("loTypeId", set.LayoutTypeId);
        WriteString("loCatId", set.LayoutCategoryId);
        WriteString("qsTypeId", set.QuickStyleTypeId);
        WriteString("qsCatId", set.QuickStyleCategoryId);
        WriteString("csTypeId", set.ColorsTypeId);
        WriteString("csCatId", set.ColorsCategoryId);
        WriteBoolean("coherent3DOff", set.Coherent3DOff);
        WriteString("phldrT", set.PlaceholderText);
        WriteBoolean("phldr", set.IsPlaceholder);
        if (set.CustomPlacement is { } placement)
        {
            WriteInteger("custAng", placement.Angle);
            WriteBoolean("custFlipVert", placement.FlipVertical);
            WriteBoolean("custFlipHor", placement.FlipHorizontal);
            WriteInteger("custSzX", placement.SizeX);
            WriteInteger("custSzY", placement.SizeY);
            WritePercentage("custScaleX", placement.ScaleX);
            WritePercentage("custScaleY", placement.ScaleY);
            WriteBoolean("custT", placement.CustomText);
            WritePercentage("custLinFactX", placement.LinearFactorX);
            WritePercentage("custLinFactY", placement.LinearFactorY);
            WritePercentage("custLinFactNeighborX", placement.NeighborFactorX);
            WritePercentage("custLinFactNeighborY", placement.NeighborFactorY);
            WritePercentage("custRadScaleRad", placement.RadialScale);
            WritePercentage("custRadScaleInc", placement.RadialIncrement);
        }

        List<PreservedPayload> own = _content.WriteAttributes(set);
        var children = new PreservedChildWriter(_content.Services, own);
        if (set.LayoutVariables is { } variables)
        {
            DiagramContentWriter.WriteChild(children, () => WriteVariables(variables));
        }

        if (set.Style is { } style)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteStyle(style));
        }

        children.Finish();
        _writer.EndElement();
    }

    private void WriteVariables(PointLayoutVariables variables)
    {
        _writer.StartElement(Prefix, "presLayoutVars");
        List<PreservedPayload> own = _content.WriteAttributes(variables);
        var children = new PreservedChildWriter(_content.Services, own);
        foreach (PointLayoutVariable variable in variables.Variables)
        {
            DiagramContentWriter.WriteChild(children, () =>
            {
                _writer.StartElement(Prefix, variable.Name, s_valueOrder);
                WriteString("val", variable.Value);
                new PreservedChildWriter(_content.Services, _content.WriteAttributes(variable)).Finish();
                _writer.EndElement();
            });
        }

        children.Finish();
        _writer.EndElement();
    }

    private void WriteFormat(PreservedChildWriter children, string name, ShapeFormat format, bool isDeclared)
    {
        if (isDeclared || format is not { Fill: null, Line: null, Effects: null, HasPreserved: false })
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteShapeProperties(name, format));
        }
    }

    private void WriteString(string name, string? value)
    {
        if (value is not null)
        {
            _writer.WriteAttribute(name, value);
        }
    }

    private void WriteInteger(string name, int? value)
    {
        if (value is { } number)
        {
            _writer.WriteInt32(name, number);
        }
    }

    private void WriteBoolean(string name, bool? value)
    {
        if (value is { } flag)
        {
            _writer.WriteBoolean(name, flag);
        }
    }

    private void WritePercentage(string name, int? value)
    {
        if (value is { } units)
        {
            _writer.WritePercentage(name, new Ratio(units), PercentageType.Percentage);
        }
    }

    // Items in the order they were added, each once.
    private sealed class OrderedSet<T> : List<T>
        where T : class
    {
        private readonly HashSet<T> _items = new(ReferenceEqualityComparer.Instance);

        public new bool Add(T item)
        {
            if (!_items.Add(item))
            {
                return false;
            }

            base.Add(item);
            return true;
        }
    }
}
