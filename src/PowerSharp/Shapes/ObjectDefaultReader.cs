// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Shapes;

/// <summary>
/// Reads an object default of a theme (<c>a:spDef</c>, <c>a:lnDef</c> or <c>a:txDef</c>, ECMA-376 Part 1, <c>CT_DefaultShapeDefinition</c>) for a new shape. The theme holds it as the XML of the file until
/// T08.05.01 gives it a typed model.
/// </summary>
/// <remarks>
/// <para>
/// <b>What PowerPoint 2019 does</b> (measured, 16.0 build 20625), and this reader too: fill, line, effects and 3D of <c>a:spPr</c> and <c>a:style</c> are copied to the shape; <c>a:bodyPr</c> is applied over the
/// body properties of the shape; of <c>a:lstStyle</c>, the attributes and children of <c>a:defPPr</c> go to the paragraph and its <c>a:defRPr</c> to the run properties, without the proofing state
/// (<c>dirty</c>, <c>err</c>, <c>smtClean</c>, <c>smtId</c>), and the levels <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c> have no effect. The transform and the geometry are ignored (FR-THM-080).
/// </para>
/// <para>
/// <b>What is left out.</b> A default belongs to the theme part, so its relationship IDs mean nothing on the page of the shape: a picture fill, a picture bullet, a hyperlink and preserved
/// content with a relationship are not copied. Neither are extensions and content outside DrawingML.
/// </para>
/// </remarks>
internal static class ObjectDefaultReader
{
    private const string PartName = "object default of a theme";
    private const string PresentationMlPrefix = "p";

    /// <summary>Reads a default into a new shape.</summary>
    /// <param name="payload">The element as the theme holds it.</param>
    /// <param name="format">The formatting of the detached new shape, which declares nothing yet. It changes only when the method succeeds.</param>
    /// <param name="body">The detached text body with the built-in defaults, which the default is laid over, or <see langword="null"/> for a line. It may change even when the method fails.</param>
    /// <param name="style">The <c>p:style</c> element of the shape, or <see langword="null"/> when the default has no style.</param>
    /// <returns><see langword="false"/> when the XML is damaged or exceeds a limit.</returns>
    internal static bool TryRead(PreservedPayload payload, ShapeFormat format, TextBody? body, out PreservedPayload? style)
    {
        style = null;
        var read = new ShapeFormat();
        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload))), PartName, ownsStream: true);

            // What the recorder keeps on a node of the body is content of the default; the rest goes to a node that nobody reads.
            var recorder = new PreservedXmlRecorder(reader, new ShapeFormat(), scope);
            if (MoveToDefault(reader) && !reader.IsEmptyElement)
            {
                int depth = reader.Depth;
                while (FillReader.NextChild(reader, depth))
                {
                    int childDepth = reader.Depth;
                    ReadChild(context, reader, recorder, payload.RelationshipReferences.Count > 0, read, body, ref style);
                    TextReadSupport.FinishChild(reader, childDepth);
                }
            }

            recorder.Complete();
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            style = null;
            return false;
        }

        format.CopyStateFrom(read);
        return true;
    }

    private static void ReadChild(
        PptxReadContext context,
        PptxPartReader reader,
        PreservedXmlRecorder recorder,
        bool hasRelationships,
        ShapeFormat format,
        TextBody? body,
        ref PreservedPayload? style)
    {
        if (!TextReadSupport.IsDrawingMl(reader))
        {
            return;
        }

        switch (reader.LocalName)
        {
            case "spPr":
                ReadShapeProperties(context, reader, hasRelationships, format);
                break;
            case "bodyPr" when body is not null:
                BodyPropertiesReader.Read(context, reader, body.Properties);
                break;
            case "lstStyle" when body is not null:
                ReadTextProperties(context, reader, recorder, hasRelationships, body.Paragraphs[0]);
                break;
            case "style":
                style = ToShapeStyle(recorder.RecordElement(PreservedAnchor.BeforeChild(0)));
                break;
            default:
                break;
        }
    }

    private static void ReadShapeProperties(PptxReadContext context, PptxPartReader reader, bool hasRelationships, ShapeFormat format)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (FillReader.IsFillChoice(reader))
            {
                Fill? fill = FillReader.Read(context, reader, NoTargets.Instance).Fill;
                format.Fill = fill is PictureFill ? null : fill;
            }
            else if (LineReader.IsLine(reader))
            {
                format.Line = LineReader.Read(context, reader).Line;
            }
            else if (EffectListReader.IsEffectList(reader) && !hasRelationships)
            {
                format.Effects = EffectListReader.Read(context, reader, NoTargets.Instance).List;
            }
            else if (EffectDagMapping.IsEffectDag(reader) && !hasRelationships)
            {
                format.Effects = EffectDagMapping.Read(context, reader, NoTargets.Instance);
            }
            else if (ThreeDReader.IsScene3D(reader))
            {
                format.Scene3D = ThreeDReader.ReadScene(context, reader).Scene;
            }
            else if (ThreeDReader.IsShape3D(reader))
            {
                format.Shape3D = ThreeDReader.ReadShape(context, reader).Shape;
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }

    private static void ReadTextProperties(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, bool hasRelationships, Paragraph paragraph)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (TextReadSupport.IsDrawingMl(reader) && string.Equals(reader.LocalName, "defPPr", StringComparison.Ordinal))
            {
                // The run properties of the default go to the end of the paragraph, where new text takes them from.
                ParagraphPropertiesReader.Read(
                    context,
                    reader,
                    paragraph.Properties,
                    recorder,
                    (runContext, runReader, runRecorder, _) => RunPropertiesReader.Read(runContext, runReader, paragraph.EndProperties, NoTargets.Instance, runRecorder));
                CleanUp(paragraph, hasRelationships);
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }

    private static void CleanUp(Paragraph paragraph, bool hasRelationships)
    {
        RunProperties run = paragraph.EndProperties;
        run.Dirty = null;
        run.SpellingError = null;
        run.SmartTagClean = null;
        run.SmartTagId = null;
        run.ClickHyperlink = null;
        run.HoverHyperlink = null;
        if (hasRelationships)
        {
            paragraph.Properties.Bullet = null;
        }

        KeepDrawingMl(paragraph.Properties);
        KeepDrawingMl(run);
    }

    private static void KeepDrawingMl(ModelNode node)
    {
        if (node.PreservedOrNull is not { } preserved)
        {
            return;
        }

        for (int i = preserved.Count - 1; i >= 0; i--)
        {
            PreservedPayload payload = preserved[i];
            if (payload.Kind != PreservedKind.Element
                || payload.RelationshipReferences.Count > 0
                || !string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal))
            {
                preserved.RemoveAt(i);
            }
        }
    }

    // a:style of a default and p:style of a shape are both CT_ShapeStyle; only the name of the element differs.
    private static PreservedPayload? ToShapeStyle(PreservedPayload source)
    {
        string text = source.Text!;
        string name = string.IsNullOrEmpty(source.Prefix) ? source.LocalName : source.Prefix + ":" + source.LocalName;
        int end = text.LastIndexOf("</", StringComparison.Ordinal);
        if (end < 0 || !text.StartsWith("<" + name, StringComparison.Ordinal))
        {
            return null;
        }

        var namespaces = new List<PreservedNamespace>(source.Namespaces);
        string prefix = PresentationMlPrefix;
        while (namespaces.Exists(declared => string.Equals(declared.Prefix, prefix, StringComparison.Ordinal))
            || text.Contains("xmlns:" + prefix + "=", StringComparison.Ordinal))
        {
            prefix += PresentationMlPrefix;
        }

        namespaces.Add(new PreservedNamespace(prefix, PptxNames.PresentationMl));
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            PptxNames.PresentationMl,
            "style",
            string.Concat("<" + prefix + ":style", text.AsSpan(name.Length + 1, end - name.Length - 1), "</" + prefix + ":style>"),
            prefix,
            namespaces);
    }

    // The wrapper declares the prefixes that the element takes from outside.
    private static string Wrap(PreservedPayload payload)
    {
        var builder = new StringBuilder(payload.Text!.Length + 256);
        builder.Append("<default");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                builder.Append(declaration.Prefix.Length == 0 ? " xmlns" : " xmlns:")
                    .Append(declaration.Prefix)
                    .Append("=\"")
                    .Append(SecurityElement.Escape(declaration.NamespaceUri))
                    .Append('"');
            }
        }

        return builder.Append('>').Append(payload.Text).Append("</default>").ToString();
    }

    // Moves to the element inside the wrapper.
    private static bool MoveToDefault(PptxPartReader reader)
    {
        int elements = 0;
        while (elements < 2 && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                elements++;
            }
        }

        return elements == 2;
    }

    // The relationships of the theme part are not known here and would mean nothing on the page of the shape.
    private sealed class NoTargets : IBlipReadHost, IHyperlinkReadHost
    {
        internal static NoTargets Instance { get; } = new();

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
