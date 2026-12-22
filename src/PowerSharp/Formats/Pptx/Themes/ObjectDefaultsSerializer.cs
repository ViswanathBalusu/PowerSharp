// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>The typed members of a <see cref="ShapeDefaults"/> and what their records cannot hold.</summary>
internal sealed class ObjectDefaultContent(ShapeFormat format, TextBodyProperties body, ListStyle listStyle)
{
    public ShapeFormat Format { get; } = format;

    public TextBodyProperties Body { get; } = body;

    public ListStyle ListStyle { get; } = listStyle;

    public FillReadDetails? Fill { get; set; }

    public LineReadDetails? Line { get; set; }

    public EffectListReadDetails? Effects { get; set; }

    public ThreeDReadDetails? Scene { get; set; }

    public ThreeDReadDetails? Shape3D { get; set; }

    // The XML that the members wrote right after they were read: while they still write it, the element of the file is kept.
    public string? Baseline { get; set; }
}

/// <summary>
/// Maps an object default of a theme (<c>CT_DefaultShapeDefinition</c>, spec 08 section 5.1, SR-THM-005) between its element and the members of
/// <see cref="ShapeDefaults"/>. Content without a member, the transform and the geometry among it, is preserved on the node that holds it.
/// </summary>
internal static class ObjectDefaultsSerializer
{
    private const string PartName = "object default of a theme";

    private const string A = DrawingColorWriter.DefaultPrefix;

    /// <summary>Gets the node that carries the relationship targets of a default: the object defaults that own it, or the default itself.</summary>
    internal static ModelNode TargetNode(ShapeDefaults defaults)
    {
        return defaults.Parent is ObjectDefaults owner ? owner : defaults;
    }

    /// <summary>Renames the relationship identifiers of an element.</summary>
    internal static PreservedPayload Rename(PreservedPayload payload, Func<string, string?> rewrite)
    {
        return RelationshipReferenceRewriter.Remap(payload, rewrite);
    }

    /// <summary>Reads an element into the members. Damaged XML leaves what was read before the damage.</summary>
    /// <returns>The style, or <see langword="null"/>.</returns>
    internal static ShapeStyleReference? Read(ShapeDefaults node, ObjectDefaultContent content, PreservedPayload payload)
    {
        ShapeStyleReference? style = null;
        _ = ThemeRelationshipTargets.TryGet(TargetNode(node), out ThemeTargetSet? targets);
        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(
                new MemoryStream(Encoding.UTF8.GetBytes(FormatStyleSerializer.Wrap(payload))),
                PartName,
                ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, node, scope);
            if (FormatStyleSerializer.MoveToEntry(reader) && !reader.IsEmptyElement)
            {
                var host = new FormatStyleSerializer.ReadHost(targets);
                int depth = reader.Depth;
                while (FillReader.NextChild(reader, depth))
                {
                    int childDepth = reader.Depth;
                    switch (TextReadSupport.IsDrawingMl(reader) ? reader.LocalName : string.Empty)
                    {
                        case "spPr":
                            ReadShapeProperties(context, reader, recorder, content, host);
                            break;
                        case "bodyPr":
                            BodyPropertiesReader.Read(context, reader, content.Body, recorder);
                            break;
                        case "lstStyle":
                            ReadListStyle(context, reader, recorder, content.ListStyle, host);
                            break;
                        case "style":
                            style = ShapeStyleMapper.ReadStyle(context, reader, recorder);
                            break;
                        default:
                            _ = recorder.RecordElement(PreservedAnchor.PartLevel);
                            break;
                    }

                    TextReadSupport.FinishChild(reader, childDepth);
                }
            }

            recorder.Complete();
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            return style;
        }

        return style;
    }

    /// <summary>Writes the members as an element.</summary>
    internal static PreservedPayload Write(ShapeDefaults node, ObjectDefaultContent content, ShapeStyleReference? style, string elementName)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var host = new FormatStyleSerializer.WriteHost(TargetNode(node));
        var emitter = new PreservedXmlEmitter(scope);
        var namespaces = new NamespaceOrder(A, PptxNames.DrawingMl);
        _ = namespaces.UseKnown("r");
        ShapeFormat format = content.Format;
        ListStyle list = content.ListStyle;
        _ = emitter.Plan(node);
        _ = emitter.Plan(format);
        _ = emitter.Plan(content.Body);
        _ = emitter.Plan(list);
        foreach ((_, ParagraphProperties level) in Levels(list))
        {
            _ = emitter.Plan(level);
            if (level.DefaultRunPropertiesOrNull is { } run)
            {
                _ = emitter.Plan(run);
                RunPropertiesWriter.RegisterNamespaces(namespaces, run);
            }
        }

        if (style is not null)
        {
            _ = emitter.Plan(style);
        }

        RegisterNamespaces(namespaces, content);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            emitter.StartRoot(writer, "style", namespaces);
            writer.StartElement(A, elementName);
            WriteShapeProperties(writer, emitter, content, host);
            BodyPropertiesWriter.Write(writer, content.Body, emitter);
            WriteListStyle(writer, emitter, scope, list, host);
            if (style is not null)
            {
                WriteStyle(writer, emitter, style);
            }

            WriteKept(writer, emitter, node, static _ => true);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        PreservedPayload payload = FormatStyleSerializer.Record(scope, stream.ToArray());
        host.Commit();
        return payload;
    }

    private static IEnumerable<(string Name, ParagraphProperties Properties)> Levels(ListStyle list)
    {
        if (list.DefaultLevel is { } defaultLevel)
        {
            yield return ("defPPr", defaultLevel);
        }

        for (int level = 0; level < 9; level++)
        {
            if (list.GetLevel(level) is { } properties)
            {
                yield return ("lvl" + (char)('1' + level) + "pPr", properties);
            }
        }
    }

    private static void ReadShapeProperties(
        PptxReadContext context,
        PptxPartReader reader,
        PreservedXmlRecorder recorder,
        ObjectDefaultContent content,
        IBlipReadHost host)
    {
        ShapeFormat format = content.Format;
        using PreservedXmlRecorder.FrameScope frame = recorder.Enter(format, static _ => 0);
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (format.Fill is null && FillReader.IsFillChoice(reader))
            {
                FillReadResult fill = FillReader.Read(context, reader, host);
                format.Fill = fill.Fill;
                content.Fill = fill.Details;
            }
            else if (format.Line is null && LineReader.IsLine(reader))
            {
                (LineProperties line, LineReadDetails details) = LineReader.Read(context, reader, host);
                format.Line = line;
                content.Line = details;
            }
            else if (format.Effects is null && EffectListReader.IsEffectList(reader))
            {
                (EffectList effects, EffectListReadDetails details) = EffectListReader.Read(context, reader, host);
                format.Effects = effects;
                content.Effects = details;
            }
            else if (format.Effects is null && EffectDagMapping.IsEffectDag(reader))
            {
                format.Effects = EffectDagMapping.Read(context, reader, host);
            }
            else if (format.Scene3D is null && ThreeDReader.IsScene3D(reader))
            {
                (Scene3D scene, ThreeDReadDetails details) = ThreeDReader.ReadScene(context, reader, host);
                format.Scene3D = scene;
                content.Scene = details;
            }
            else if (format.Shape3D is null && ThreeDReader.IsShape3D(reader))
            {
                (Shape3D shape, ThreeDReadDetails details) = ThreeDReader.ReadShape(context, reader, host);
                format.Shape3D = shape;
                content.Shape3D = details;
            }
            else
            {
                _ = recorder.RecordElement(PreservedAnchor.PartLevel);
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }

    private static void ReadListStyle(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, ListStyle list, IBlipReadHost images)
    {
        using PreservedXmlRecorder.FrameScope frame = recorder.Enter(list, static _ => 0);
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            int childDepth = reader.Depth;
            if (LevelOf(reader) is { } level)
            {
                ParagraphProperties properties = level < 0 ? list.GetOrCreateDefaultLevel() : list.GetOrCreateLevel(level);
                ParagraphPropertiesReader.Read(
                    context,
                    reader,
                    properties,
                    recorder,
                    (runContext, runReader, runRecorder, target) =>
                        _ = RunPropertiesReader.Read(runContext, runReader, target, NoHyperlinks.Instance, runRecorder, images));
            }
            else
            {
                _ = recorder.RecordElement(PreservedAnchor.PartLevel);
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }

    // -1 for a:defPPr, 0 to 8 for a:lvl1pPr to a:lvl9pPr, else null.
    private static int? LevelOf(PptxPartReader reader)
    {
        if (!TextReadSupport.IsDrawingMl(reader))
        {
            return null;
        }

        string name = reader.LocalName;
        if (string.Equals(name, "defPPr", StringComparison.Ordinal))
        {
            return -1;
        }

        return name is ['l', 'v', 'l', >= '1' and <= '9', 'p', 'P', 'r'] ? name[3] - '1' : null;
    }

    private static void RegisterNamespaces(NamespaceOrder namespaces, ObjectDefaultContent content)
    {
        ShapeFormat format = content.Format;
        if (format.Fill is { } fill)
        {
            FillWriter.RegisterNamespaces(namespaces, fill, content.Fill);
        }

        if (format.Line is { } line)
        {
            LineWriter.RegisterNamespaces(namespaces, line, content.Line);
        }

        if (format.Effects is EffectList effects)
        {
            EffectListWriter.RegisterNamespaces(namespaces, effects, content.Effects);
        }
        else if (format.Effects is EffectDag dag)
        {
            EffectDagMapping.RegisterNamespaces(namespaces, dag.Root);
        }

        ThreeDWriter.RegisterNamespaces(namespaces);
    }

    private static void WriteShapeProperties(
        PptxXmlWriter writer,
        PreservedXmlEmitter emitter,
        ObjectDefaultContent content,
        IBlipWriteHost host)
    {
        ShapeFormat format = content.Format;
        writer.StartElement(A, "spPr");
        WriteKeptAttributes(writer, emitter, format);
        WriteKept(writer, emitter, format, static name => name is "xfrm" or "custGeom" or "prstGeom");
        if (format.Fill is { } fill)
        {
            _ = FillWriter.Write(writer, fill, host, content.Fill, A);
        }

        if (format.Line is { } line)
        {
            _ = LineWriter.Write(writer, line, content.Line, A, blipHost: host);
        }

        if (format.Effects is EffectList effects)
        {
            _ = EffectListWriter.Write(writer, effects, host, content.Effects, A);
        }
        else if (format.Effects is EffectDag dag)
        {
            _ = EffectDagMapping.Write(writer, dag, host);
        }

        _ = ThreeDWriter.WriteScene(writer, format.Scene3D, content.Scene, A, host);
        _ = ThreeDWriter.WriteShape(writer, format.Shape3D, content.Shape3D, A, host);
        WriteKept(writer, emitter, format, static name => name is not ("xfrm" or "custGeom" or "prstGeom"));
        writer.EndElement();
    }

    private static void WriteListStyle(PptxXmlWriter writer, PreservedXmlEmitter emitter, OperationScope scope, ListStyle list, IBlipWriteHost images)
    {
        RunPropertiesElementWriter runs = RunPropertiesWriter.CreateElementWriter(NoHyperlinks.Instance, images: images);
        writer.StartElement(A, "lstStyle");
        WriteKeptAttributes(writer, emitter, list);
        foreach ((string name, ParagraphProperties properties) in Levels(list))
        {
            ParagraphPropertiesWriter.Write(writer, scope, PartName, name, properties, emitter, runs, prefix: A);
        }

        WriteKept(writer, emitter, list, static _ => true);
        writer.EndElement();
    }

    private static void WriteStyle(PptxXmlWriter writer, PreservedXmlEmitter emitter, ShapeStyleReference style)
    {
        writer.StartElement(A, "style");
        WriteKeptAttributes(writer, emitter, style);
        WriteReference(writer, "lnRef", style.Line);
        WriteReference(writer, "fillRef", style.Fill);
        WriteReference(writer, "effectRef", style.Effect);
        writer.StartElement(A, "fontRef");
        writer.WriteAttribute(
            "idx",
            style.UnknownCollection ?? style.Font.Collection switch
            {
                ThemeFontCollectionIndex.Major => "major",
                ThemeFontCollectionIndex.Minor => "minor",
                _ => "none",
            });
        WriteColor(writer, style.Font.Color);
        writer.EndElement();
        WriteKept(writer, emitter, style, static _ => true);
        writer.EndElement();
    }

    private static void WriteReference(PptxXmlWriter writer, string name, StyleMatrixReference reference)
    {
        writer.StartElement(A, name);
        writer.WriteAttribute("idx", XmlConvert.ToString(reference.Index));
        WriteColor(writer, reference.Color);
        writer.EndElement();
    }

    private static void WriteColor(PptxXmlWriter writer, Primitives.Colors.ColorSpec? color)
    {
        if (color is not null)
        {
            DrawingColorWriter.WriteChoice(writer, color, addMissingLastColor: false);
        }
    }

    private static void WriteKeptAttributes(PptxXmlWriter writer, PreservedXmlEmitter emitter, ModelNode node)
    {
        foreach (PreservedPayload payload in node.PreservedOrNull is { } kept ? [.. kept] : (PreservedPayload[])[])
        {
            if (payload.Kind == PreservedKind.Attribute)
            {
                _ = emitter.WritePayload(writer.Writer, payload);
            }
        }
    }

    private static void WriteKept(PptxXmlWriter writer, PreservedXmlEmitter emitter, ModelNode node, Func<string?, bool> select)
    {
        foreach (PreservedPayload payload in node.PreservedOrNull is { } kept ? [.. kept] : (PreservedPayload[])[])
        {
            if (payload.Kind != PreservedKind.Attribute && select(payload.LocalName))
            {
                _ = emitter.WritePayload(writer.Writer, payload);
            }
        }
    }

    // An object default has no relationship of its own to a hyperlink target: the theme part is not a page.
    private sealed class NoHyperlinks : IHyperlinkReadHost, IHyperlinkWriteHost
    {
        internal static NoHyperlinks Instance { get; } = new();

        public Packaging.Opc.Relationship? GetRelationship(string id)
        {
            return null;
        }

        public Slide? FindSlide(Packaging.Opc.PartName part)
        {
            return null;
        }

        public CustomShow? FindCustomShow(uint id)
        {
            return null;
        }

        public bool TryReadAudio(Packaging.Opc.Relationship relationship, out ReadOnlyMemory<byte> wav)
        {
            wav = default;
            return false;
        }

        public string AddExternalRelationship(string target)
        {
            return string.Empty;
        }

        public string? AddSlideRelationship(Slide slide)
        {
            return null;
        }

        public uint? GetCustomShowId(CustomShow show)
        {
            return null;
        }

        public string AddAudioRelationship(HyperlinkSound sound)
        {
            return string.Empty;
        }
    }
}
