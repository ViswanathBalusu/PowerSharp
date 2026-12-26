// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Writes <c>dsp:drawing</c>, the root of the drawing part (SR-SMA-100, SR-SMA-101, SR-SMA-107, [MS-ODRAWXML] CT_Drawing). A group that was read is written as it was read while none of its shapes was edited;
/// otherwise its shapes are written without the group, at the places that the model gives them (SR-SMA-105).
/// </summary>
internal sealed class DrawingPartWriter
{
    private const string Prefix = "dsp";
    private const string Dsp = DataModelExtensions.Dsp;

    private static readonly PptxAttributeOrder s_shapeOrder = new("modelId");
    private static readonly PptxAttributeOrder s_nonVisualOrder = new("id", "name");

    private readonly SmartArtDrawing _drawing;
    private readonly PptxXmlWriter _writer;
    private readonly DiagramContentWriter _content;
    private readonly bool _isCanonical;

    // The groups that are written as they were read.
    private readonly HashSet<PreservedPayload> _groups = new(ReferenceEqualityComparer.Instance);

    private DrawingPartWriter(SmartArtDrawing drawing, PptxXmlWriter writer, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks, bool isCanonical)
    {
        _drawing = drawing;
        _writer = writer;
        _isCanonical = isCanonical;
        _content = new DiagramContentWriter(writer, images, hyperlinks, Prefix, Dsp);
    }

    /// <summary>Writes the part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="drawing">The drawing.</param>
    /// <param name="read">The hashes of the shapes as they were read (<see cref="GetShapeHashes"/>), or empty for a drawing that was not read.</param>
    /// <param name="images">Makes the image relationships of the part (FR-SMA-210).</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships of the part.</param>
    public static void Write(PptxXmlWriter writer, SmartArtDrawing drawing, ImmutableArray<UInt128> read, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        var part = new DrawingPartWriter(drawing, writer, images, hyperlinks, isCanonical: false);
        part.KeepGroups(read);
        part.Write();
    }

    /// <summary>
    /// Gets a hash of what each shape writes, which tells the shapes that were edited. Equal shapes have equal hashes, and so has a copy. They are compared within one process only.
    /// </summary>
    /// <param name="drawing">The drawing.</param>
    /// <param name="limits">The limits of the operation.</param>
    /// <returns>The hashes in the order of the shapes.</returns>
    public static ImmutableArray<UInt128> GetShapeHashes(SmartArtDrawing drawing, ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        ImmutableArray<UInt128>.Builder hashes = ImmutableArray.CreateBuilder<UInt128>(drawing.Shapes.Count);
        using var scope = new OperationScope(limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var output = new MemoryStream();
        foreach (SmartArtDrawingShape shape in drawing.Shapes)
        {
            output.SetLength(0);
            using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/canonical.xml"))
            {
                new DrawingPartWriter(drawing, writer, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, isCanonical: true).WriteAlone(shape);
                writer.Complete();
            }

            hashes.Add(XxHash128.HashToUInt128(output.GetBuffer().AsSpan(0, (int)output.Length)));
        }

        return hashes.MoveToImmutable();
    }

    private void KeepGroups(ImmutableArray<UInt128> read)
    {
        foreach (PreservedPayload payload in _drawing.PreservedOrNull ?? Enumerable.Empty<PreservedPayload>())
        {
            if (IsGroup(payload))
            {
                _ = _groups.Add(payload);
            }
        }

        if (_groups.Count == 0)
        {
            return;
        }

        ImmutableArray<UInt128> now = GetShapeHashes(_drawing, _writer.Scope.Limits);
        for (int i = 0; i < now.Length; i++)
        {
            if (_drawing.Shapes[i].Group is { } group && (i >= read.Length || read[i] != now[i]))
            {
                _ = _groups.RemoveWhere(group.IsSameEntryAs);
            }
        }
    }

    private static bool IsGroup(PreservedPayload payload)
    {
        return payload is { Kind: PreservedKind.Element, LocalName: "grpSp", NamespaceUri: Dsp };
    }

    private bool IsInKeptGroup(SmartArtDrawingShape shape)
    {
        return shape.Group is { } group && _groups.Any(group.IsSameEntryAs);
    }

    private void Write()
    {
        NamespaceOrder namespaces = CreateNamespaces();
        _content.Plan(_drawing);
        _content.Plan(_drawing.RootNode);
        _content.Plan(_drawing.GroupPropertiesNode);
        SmartArtDrawingShape[] shapes = [.. _drawing.Shapes.Where(shape => !IsInKeptGroup(shape))];
        foreach (SmartArtDrawingShape shape in shapes)
        {
            Prepare(namespaces, shape);
        }

        _content.Emitter.StartRoot(_writer, "drawing", namespaces);
        var children = new PreservedChildWriter(_content.Services, _content.WriteAttributes(_drawing.RootNode));
        DiagramContentWriter.WriteChild(children, WriteTree);
        children.Finish();
        _writer.EndElement();
    }

    private void WriteAlone(SmartArtDrawingShape shape)
    {
        NamespaceOrder namespaces = CreateNamespaces();
        Prepare(namespaces, shape);
        _content.Emitter.StartRoot(_writer, "drawing", namespaces);
        WriteShape(shape);
        _writer.EndElement();
    }

    private static NamespaceOrder CreateNamespaces()
    {
        var namespaces = new NamespaceOrder(Prefix, Dsp);
        _ = namespaces.UseKnown("a");
        return namespaces;
    }

    private void Prepare(NamespaceOrder namespaces, SmartArtDrawingShape shape)
    {
        _content.Plan(shape);
        _content.Plan(shape.Style);
        if (shape.NonVisualProperties is { } nonVisual)
        {
            _ = _content.Emitter.Plan(nonVisual);
        }

        _content.PrepareShape(namespaces, shape.Properties, shape.Properties);
        if (shape.Text is { } text)
        {
            _content.PrepareText(namespaces, text);
        }

        if (shape.TextTransform is { } transform)
        {
            // The placement as it was read holds what the element keeps; a group has moved the transform since.
            var placement = new SmartArtShapeProperties { Transform = transform, ReadDetails = shape.TextPlacement?.ReadDetails };
            if (shape.TextPlacement is { } read)
            {
                ShapeFormat.CopyPreserved(read, placement);
            }

            _content.PrepareShape(namespaces, shape, placement);
        }
    }

    private void WriteTree()
    {
        _writer.StartElement(Prefix, "spTree");
        List<PreservedPayload> own = _content.WriteAttributes(_drawing);
        _ = own.RemoveAll(payload => IsGroup(payload) && !_groups.Contains(payload));
        PreservedPayload[] header = _drawing.GroupPropertiesNode.HasPreserved ? [.. _drawing.GroupPropertiesNode.Preserved] : [];
        WriteHeader(header, "nvGrpSpPr", () => WriteNonVisual("nvGrpSpPr", string.Empty, "cNvGrpSpPr"));
        WriteHeader(header, "grpSpPr", () => WriteEmpty("grpSpPr"));
        var children = new PreservedChildWriter(_content.Services, own);
        foreach (SmartArtDrawingShape shape in _drawing.Shapes)
        {
            // The anchors count the shapes of a group too.
            DiagramContentWriter.WriteChild(children, () =>
            {
                if (!IsInKeptGroup(shape))
                {
                    WriteShape(shape);
                }
            });
        }

        children.Before(0, counting: true);
        _content.WriteExtensions("spTree", _drawing, own);
        children.Finish();
        _writer.EndElement();
    }

    private void WriteHeader(PreservedPayload[] kept, string name, Action write)
    {
        bool found = false;
        foreach (PreservedPayload payload in kept.Where(payload => payload.LocalName == name))
        {
            _content.WritePayload(_writer, payload);
            found = true;
        }

        if (!found)
        {
            write();
        }
    }

    // The form that PowerPoint writes (docs/smartart/engine-notes.md).
    private void WriteNonVisual(string name, string shapeName, string drawingName)
    {
        _writer.StartElement(Prefix, name);
        _writer.StartElement(Prefix, "cNvPr", s_nonVisualOrder);
        _writer.WriteInt32("id", 0);
        _writer.WriteAttribute("name", shapeName);
        _writer.EndElement();
        WriteEmpty(drawingName);
        _writer.EndElement();
    }

    private void WriteEmpty(string name)
    {
        _writer.StartElement(Prefix, name);
        _writer.EndElement();
    }

    private void WriteShape(SmartArtDrawingShape shape)
    {
        _writer.StartElement(Prefix, "sp", s_shapeOrder);
        _writer.WriteAttribute("modelId", shape.ModelId);
        List<PreservedPayload> own = _content.WriteAttributes(shape);
        var children = new PreservedChildWriter(_content.Services, own);
        DiagramContentWriter.WriteChild(children, () =>
        {
            if (shape.NonVisualProperties is { } nonVisual)
            {
                _content.WritePayload(_writer, nonVisual);
            }
            else
            {
                WriteNonVisual("nvSpPr", shape.Name, "cNvSpPr");
            }
        });
        DiagramContentWriter.WriteChild(children, () => _content.WriteShapeProperties("spPr", shape.Properties));
        if (shape.Style is { } style)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteStyle(style));
        }

        if (shape.Text is { } text)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteText("txBody", text, _isCanonical ? null : shape.TextDetails));
        }

        if (shape.TextTransform is not null)
        {
            DiagramContentWriter.WriteChild(children, () => _content.WriteTransform("txXfrm", shape));
        }

        children.Before(0, counting: true);
        _content.WriteExtensions("sp", shape, own);
        children.Finish();
        _writer.EndElement();
    }
}
