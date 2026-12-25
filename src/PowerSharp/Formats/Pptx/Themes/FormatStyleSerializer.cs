// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>A style entry as chapter 10 records, with what the records cannot hold, which a write of an edited entry gives back.</summary>
internal sealed record FormatStyleEntry(object Value)
{
    public FillReadDetails? Fill { get; init; }

    public LineReadDetails? Line { get; init; }

    public EffectListReadDetails? Effects { get; init; }

    public ThreeDReadDetails? Scene { get; init; }

    public ThreeDReadDetails? Shape3D { get; init; }

    // The attributes and children of a:effectStyle that no record holds.
    public IReadOnlyList<PreservedPayload> Unknown { get; init; } = [];

    // The targets of the relationships of the scheme when the entry was read; another set means the entry is read again.
    public ThemeTargetSet? Targets { get; init; }
}

/// <summary>
/// Maps one entry of a style list of a theme (<c>a:fmtScheme</c>, spec 08 section 5.1, SR-THM-004) between the XML that the format scheme holds and the records of
/// chapter 10, with the readers and writers of DrawingML. The XML stays the source of truth: an entry that nobody replaces is written back as it was read.
/// </summary>
internal static class FormatStyleSerializer
{
    private const string PartName = "style of a theme";

    private const string RootName = "style";

    /// <summary>Reads an entry.</summary>
    /// <param name="scheme">The scheme that holds it, whose relationship targets give the images of picture fills.</param>
    /// <param name="list">The list of the entry.</param>
    /// <param name="payload">The entry element.</param>
    /// <returns>The records. An entry that cannot be read is no fill, an empty line or an empty effect style.</returns>
    internal static FormatStyleEntry Read(FormatScheme scheme, FormatStyleList list, PreservedPayload payload)
    {
        _ = ThemeRelationshipTargets.TryGet(scheme, out ThemeTargetSet? targets);
        try
        {
            using OperationScope scope = NewScope();
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(Wrap(payload))), PartName, ownsStream: true);
            var node = new ShapeFormat();
            var recorder = new PreservedXmlRecorder(reader, node, scope);
            FormatStyleEntry? entry = null;
            if (MoveToEntry(reader))
            {
                var host = new ReadHost(targets);
                entry = list switch
                {
                    FormatStyleList.Line => ReadLine(context, reader, host),
                    FormatStyleList.Effect => ReadEffect(context, reader, recorder, node, host),
                    _ => ReadFill(context, reader, host),
                };
            }

            recorder.Complete();
            return (entry ?? Fallback(list)) with { Targets = targets };
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException)
        {
            return Fallback(list) with { Targets = targets };
        }
    }

    /// <summary>Writes a value as the XML of an entry. Relationships that a picture needs are added to the targets of the scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <param name="value">A <see cref="Fill"/>, a <see cref="LineProperties"/> or an <see cref="EffectStyle"/>.</param>
    /// <param name="previous">The entry that the value replaces, whose unknown content is kept where the value is of the same kind, or <see langword="null"/>.</param>
    /// <returns>The payload.</returns>
    /// <exception cref="ArgumentException">A picture of the value is not an image of the presentation of the scheme.</exception>
    internal static PreservedPayload Write(FormatScheme scheme, object value, FormatStyleEntry? previous)
    {
        using OperationScope scope = NewScope();
        var host = new WriteHost(scheme);
        var emitter = new PreservedXmlEmitter(scope);
        var namespaces = new NamespaceOrder(DrawingColorWriter.DefaultPrefix, PptxNames.DrawingMl);
        _ = namespaces.UseKnown("r");
        IReadOnlyList<PreservedPayload> unknown = value is EffectStyle && previous is not null ? previous.Unknown : [];
        foreach (PreservedPayload payload in unknown)
        {
            _ = emitter.Plan(payload);
        }

        Register(namespaces, value, previous);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            emitter.StartRoot(writer, RootName, namespaces);
            switch (value)
            {
                case Fill fill:
                    _ = FillWriter.Write(writer, fill, host, FillDetails(previous, fill), DrawingColorWriter.DefaultPrefix);
                    break;
                case LineProperties line:
                    _ = LineWriter.Write(writer, line, previous?.Line, DrawingColorWriter.DefaultPrefix, blipHost: host);
                    break;
                default:
                    WriteEffectStyle(writer, emitter, (EffectStyle)value, previous, unknown, host);
                    break;
            }

            writer.EndElement();
            writer.Complete();
        }

        PreservedPayload entry = Record(scope, stream.ToArray());
        host.Commit();
        return entry;
    }

    // Whether replacing the old markup by the new one loses branches of mc:AlternateContent blocks that nothing read (PS2112).
    internal static bool LosesBranches(PreservedPayload old, PreservedPayload replacement)
    {
        return CountBlocksWithUnusedBranches(old) > CountBlocksWithUnusedBranches(replacement);
    }

    private static int CountBlocksWithUnusedBranches(PreservedPayload payload)
    {
        if (!payload.Text!.Contains("AlternateContent", StringComparison.Ordinal))
        {
            return 0;
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(Wrap(payload)), settings);
        var branches = new Stack<int>();
        int blocks = 0;
        try
        {
            while (reader.Read())
            {
                if (!string.Equals(reader.NamespaceURI, PptxNames.MarkupCompatibility, StringComparison.Ordinal))
                {
                    continue;
                }

                if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "AlternateContent" && !reader.IsEmptyElement)
                {
                    branches.Push(0);
                }
                else if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "Choice" or "Fallback" && branches.Count > 0)
                {
                    branches.Push(branches.Pop() + 1);
                }
                else if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName is "AlternateContent" && branches.Count > 0 && branches.Pop() > 1)
                {
                    blocks++;
                }
            }
        }
        catch (XmlException)
        {
            return blocks;
        }

        return blocks;
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }

    private static FormatStyleEntry Fallback(FormatStyleList list)
    {
        return new FormatStyleEntry(list switch
        {
            FormatStyleList.Line => new LineProperties(),
            FormatStyleList.Effect => new EffectStyle(null, null, null),
            _ => Formatting.Fill.None,
        });
    }

    private static FormatStyleEntry? ReadFill(PptxReadContext context, PptxPartReader reader, IBlipReadHost host)
    {
        FillReadResult read = FillReader.Read(context, reader, host);
        return read.Fill is null ? null : new FormatStyleEntry(read.Fill) { Fill = read.Details };
    }

    private static FormatStyleEntry ReadLine(PptxReadContext context, PptxPartReader reader, IBlipReadHost host)
    {
        (LineProperties line, LineReadDetails details) = LineReader.Read(context, reader, host);
        return new FormatStyleEntry(line) { Line = details };
    }

    private static FormatStyleEntry ReadEffect(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, ModelNode node, IBlipReadHost host)
    {
        var style = new EffectStyle(null, null, null);
        var entry = new FormatStyleEntry(style);
        _ = recorder.RecordUnknownAttributes(static (_, _) => false);
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (style.Effects is null && EffectListReader.IsEffectList(reader))
                {
                    (EffectList effects, EffectListReadDetails details) = EffectListReader.Read(context, reader, host);
                    style = style with { Effects = effects };
                    entry = entry with { Effects = details };
                }
                else if (style.Effects is null && EffectDagMapping.IsEffectDag(reader))
                {
                    style = style with { Effects = EffectDagMapping.Read(context, reader, host) };
                }
                else if (style.Scene is null && ThreeDReader.IsScene3D(reader))
                {
                    (Scene3D scene, ThreeDReadDetails details) = ThreeDReader.ReadScene(context, reader, host);
                    style = style with { Scene = scene };
                    entry = entry with { Scene = details };
                }
                else if (style.Shape3D is null && ThreeDReader.IsShape3D(reader))
                {
                    (Shape3D shape, ThreeDReadDetails details) = ThreeDReader.ReadShape(context, reader, host);
                    style = style with { Shape3D = shape };
                    entry = entry with { Shape3D = details };
                }
                else
                {
                    _ = recorder.RecordElement(PreservedAnchor.PartLevel);
                }

                TextReadSupport.FinishChild(reader, childDepth);
            }
        }

        return entry with { Value = style, Unknown = node.PreservedOrNull is { } kept ? [.. kept] : [] };
    }

    // The details of a fill stay while it keeps its kind, as for the fill of a shape.
    private static FillReadDetails? FillDetails(FormatStyleEntry? previous, Fill fill)
    {
        return previous?.Value.GetType() == fill.GetType() ? previous.Fill : null;
    }

    private static void Register(NamespaceOrder namespaces, object value, FormatStyleEntry? previous)
    {
        switch (value)
        {
            case Fill fill:
                FillWriter.RegisterNamespaces(namespaces, fill, FillDetails(previous, fill));
                break;
            case LineProperties line:
                LineWriter.RegisterNamespaces(namespaces, line, previous?.Line);
                break;
            default:
                var style = (EffectStyle)value;
                if (style.Effects is EffectList list)
                {
                    EffectListWriter.RegisterNamespaces(namespaces, list, previous?.Effects);
                }
                else if (style.Effects is EffectDag dag)
                {
                    EffectDagMapping.RegisterNamespaces(namespaces, dag.Root);
                }

                ThreeDWriter.RegisterNamespaces(namespaces);
                break;
        }
    }

    private static void WriteEffectStyle(
        PptxXmlWriter writer,
        PreservedXmlEmitter emitter,
        EffectStyle style,
        FormatStyleEntry? previous,
        IReadOnlyList<PreservedPayload> unknown,
        IBlipWriteHost host)
    {
        writer.StartElement(DrawingColorWriter.DefaultPrefix, "effectStyle");
        foreach (PreservedPayload attribute in unknown)
        {
            if (attribute.Kind == PreservedKind.Attribute)
            {
                _ = emitter.WritePayload(writer.Writer, attribute);
            }
        }

        // CT_EffectStyleItem requires an effect list or graph.
        if (style.Effects is EffectDag dag)
        {
            _ = EffectDagMapping.Write(writer, dag, host);
        }
        else
        {
            _ = EffectListWriter.Write(writer, style.Effects as EffectList ?? EffectList.Empty, host, previous?.Effects, DrawingColorWriter.DefaultPrefix);
        }

        _ = ThreeDWriter.WriteScene(writer, style.Scene, previous?.Scene, DrawingColorWriter.DefaultPrefix, host);
        _ = ThreeDWriter.WriteShape(writer, style.Shape3D, previous?.Shape3D, DrawingColorWriter.DefaultPrefix, host);
        foreach (PreservedPayload element in unknown)
        {
            if (element.Kind != PreservedKind.Attribute)
            {
                _ = emitter.WritePayload(writer.Writer, element);
            }
        }

        writer.EndElement();
    }

    // Takes the entry out of the written fragment as the reader of a theme part does, with its declarations and relationship references.
    internal static PreservedPayload Record(OperationScope scope, byte[] xml)
    {
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(xml), PartName, ownsStream: true);
        var node = new ShapeFormat();
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        _ = MoveToEntry(reader);
        PreservedPayload entry = recorder.RecordElement(PreservedAnchor.PartLevel);
        _ = node.Preserved.Remove(entry);
        recorder.Complete();
        return entry;
    }

    // Moves to the element inside the root.
    internal static bool MoveToEntry(PptxPartReader reader)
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

    // The wrapper declares the prefixes that the element takes from outside.
    internal static string Wrap(PreservedPayload payload)
    {
        var builder = new StringBuilder(payload.Text!.Length + 256);
        builder.Append('<').Append(RootName);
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

        return builder.Append('>').Append(payload.Text).Append("</").Append(RootName).Append('>').ToString();
    }

    // The relationships of the theme part, by what the load recorded about their targets.
    internal sealed class ReadHost(ThemeTargetSet? targets) : IBlipReadHost
    {
        public Relationship? GetRelationship(string id)
        {
            if (targets is null || !targets.Targets.TryGetValue(id, out ThemeRelationshipTarget target))
            {
                return null;
            }

            return target.ExternalTarget is { } external
                ? new Relationship(id, target.Type ?? RelationshipBlipWriteHost.ImageRelationshipType, external, TargetMode.External)
                : new Relationship(id, RelationshipBlipWriteHost.ImageRelationshipType, id, TargetMode.Internal);
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            image = default;
            if (targets is null || !targets.Targets.TryGetValue(relationship.Id, out ThemeRelationshipTarget target) || target.Image is not { } found)
            {
                return false;
            }

            image = found.Reference;
            return true;
        }
    }

    // Gives the relationships of a new entry identifiers: the one that the scheme has for the same target, or a new one with its target.
    internal sealed class WriteHost : IBlipWriteHost
    {
        private readonly ModelNode _scheme;
        private readonly ThemeTargetSet? _set;
        private readonly Dictionary<string, ThemeRelationshipTarget> _added = new(StringComparer.Ordinal);
        private readonly Presentation? _presentation;
        private HashSet<string>? _used;

        public WriteHost(ModelNode scheme)
        {
            _scheme = scheme;
            _ = ThemeRelationshipTargets.TryGet(scheme, out _set);
            _presentation = ThemeRelationshipTargets.PresentationOf(scheme);
        }

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            if (image.IsDefault)
            {
                return null;
            }

            bool layer = role == BlipImageRole.ImageLayer;
            foreach ((string id, ThemeRelationshipTarget target) in All())
            {
                if (target.Image is { } known && known.Reference.Equals(image) && target.IsImageLayer == layer)
                {
                    return id;
                }
            }

            PresentationImage found = _presentation?.Images.Find(image)
                ?? throw new ArgumentException("The picture of a theme style must be an image of the presentation that the theme belongs to.", nameof(image));
            return Add(new ThemeRelationshipTarget(found, null, null, layer));
        }

        public string AddLinkRelationship(Uri link)
        {
            foreach ((string id, ThemeRelationshipTarget target) in All())
            {
                if (string.Equals(target.ExternalTarget, link.OriginalString, StringComparison.Ordinal))
                {
                    return id;
                }
            }

            return Add(new ThemeRelationshipTarget(null, RelationshipBlipWriteHost.ImageRelationshipType, link.OriginalString, false));
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return id;
        }

        // Records the new targets. The scheme no longer matches the part it was read from, so the save names every relationship again.
        public void Commit()
        {
            if (_added.Count == 0)
            {
                return;
            }

            var targets = new Dictionary<string, ThemeRelationshipTarget>(StringComparer.Ordinal);
            foreach ((string id, ThemeRelationshipTarget target) in All())
            {
                targets[id] = target;
            }

            ThemeRelationshipTargets.Set(_scheme, new ThemeTargetSet(targets, new object(), string.Empty));
            ThemeRelationshipTargets.AttachNode(_presentation, _scheme);
        }

        private IEnumerable<KeyValuePair<string, ThemeRelationshipTarget>> All()
        {
            if (_set is not null)
            {
                foreach (KeyValuePair<string, ThemeRelationshipTarget> pair in _set.Targets)
                {
                    yield return pair;
                }
            }

            foreach (KeyValuePair<string, ThemeRelationshipTarget> pair in _added)
            {
                yield return pair;
            }
        }

        private string Add(ThemeRelationshipTarget target)
        {
            // The references of a theme include the object defaults that are being written here, so those only avoid the targets.
            _used ??= _scheme is FormatScheme && _scheme.Parent is Theme theme ? ThemeRelationshipReferences.Of(theme) : [];
            int number = 1;
            string id;
            do
            {
                id = (_scheme is FormatScheme ? "rIdS" : "rIdD") + (number++).ToString(CultureInfo.InvariantCulture);
            }
            while (_used.Contains(id) || _added.ContainsKey(id) || (_set?.Targets.ContainsKey(id) ?? false));

            _added.Add(id, target);
            return id;
        }
    }
}
