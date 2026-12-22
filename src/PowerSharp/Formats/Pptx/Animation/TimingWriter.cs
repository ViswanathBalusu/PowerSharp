// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Writes <c>p:timing</c> (SR-ANI-001 to SR-ANI-005). What was read is the start, and only what the model changed is written into it. Colors and sounds are placeholders until <see cref="Finish"/>, so that
/// the element can be made without a part, to compare it or to copy a page.
/// </summary>
internal sealed class TimingWriter
{
    private readonly Dictionary<ColorSpec, int> _colors = [];
    private HashSet<uint> _references = [];

    /// <summary>Tells whether a timing is what was read.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="loaded">What it was read from.</param>
    /// <returns><see langword="true"/> when writing it would change nothing but the form.</returns>
    public static bool IsUnchanged(SlideTiming timing, LoadedTiming loaded)
    {
        if (timing.IsReadOnly)
        {
            return true;
        }

        var writer = new TimingWriter();
        return XNode.DeepEquals(writer.Write(timing), writer.Write(TimingReader.ReadElement(loaded, TimingReadContext.Again)));
    }

    /// <summary>Makes the element of a timing.</summary>
    /// <param name="timing">The timing, which is not read-only.</param>
    /// <returns>The <c>p:timing</c> with placeholders, or <see langword="null"/> for a new timing that is empty (SR-ANI-003).</returns>
    public XElement? Write(SlideTiming timing)
    {
        XElement? origin = timing.Loaded?.Element;
        ParallelTimeNode? root = timing.HasRoot ? timing.Root : null;
        _references = root is null ? [] : ReferencesOf(root);

        // Reading the root of a timing without one creates it, which is no change.
        List<XElement> nodes = root is null || (root.ReadFrom is null && root.ChildrenOrNull is not { Count: > 0 }) ? [] : [WriteNode(root)];
        List<XElement> builds = [.. (timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).Select(WriteBuild)];
        XElement? nodeList = TimingMerge.MergeItems(origin?.Element(TimingXml.NodeList), TimingXml.NodeList, nodes);
        XElement? buildList = TimingMerge.MergeItems(origin?.Element(TimingXml.BuildList), TimingXml.BuildList, builds);
        XElement fresh = TimingXml.Element(PptxNames.Timing, nodeList, buildList);
        return origin is not null ? TimingMerge.Merge(origin, TimingXml.Element(PptxNames.Timing), fresh)
            : fresh.HasElements ? fresh
            : null;
    }

    /// <summary>Puts the colors and the relationships of the sounds into an element of <see cref="Write"/>.</summary>
    /// <param name="timing">The element, which is changed.</param>
    /// <param name="part">The writer of the part.</param>
    /// <param name="addSound">Gives the relationship of an audio.</param>
    public static void Finish(XElement timing, PptxXmlWriter part, Func<BlobId, string>? addSound)
    {
        foreach (XElement element in timing.Descendants().ToArray())
        {
            object? value = element.Annotation<TimingValue>()?.Value;
            if (element.Name == TimingXml.Color)
            {
                element.ReplaceWith(GraphicDataXml.Render(part, static _ => { }, writer => DrawingColorWriter.WriteChoice(writer, (ColorSpec)value!)));
            }
            else if (element.Name == TimingXml.SoundTarget && value is BlobId sound)
            {
                element.SetAttributeValue(TimingXml.Embed, TransitionSoundMapping.Add(sound, addSound));
            }
        }
    }

    private XElement WriteNode(TimeNode node)
    {
        XElement? common = CommonOf(node.ReadFrom);
        XElement? children = WriteList(common?.Element(TimingXml.ChildList), TimingXml.ChildList, node.ChildrenOrNull);
        XElement? subNodes = WriteList(common?.Element(TimingXml.SubNodeList), TimingXml.SubNodeList, node.SubNodesOrNull);

        // A node that the file has without an ID gets one in the model; it is written only where a condition needs it.
        bool hasId = node.Timing.HasId && (common is null || common.Attribute("id") is not null || _references.Contains(node.Timing.Id));
        XElement fresh = TimeNodeWriter.Write(node, hasId, [children, subNodes], NumberOf);
        if (node.ReadFrom is not { } origin)
        {
            return fresh;
        }

        TimeNode before = TimeNodeReader.Read(origin, TimingReadContext.Again, deep: false)!;
        return WithSource(TimingMerge.Merge(origin, TimeNodeWriter.Write(before, before.Timing.HasId, [], NumberOf), fresh), origin);
    }

    private XElement? WriteList(XElement? origin, XName name, TimeNodeList? nodes)
    {
        return TimingMerge.MergeItems(origin, name, [.. (nodes ?? Enumerable.Empty<TimeNode>()).Select(WriteNode)]);
    }

    private XElement WriteBuild(BuildEntry entry)
    {
        XElement? origin = entry.ReadFrom;
        XElement? templates = entry is ParagraphBuild text
            ? TimingMerge.MergeItems(origin?.Element(TimingXml.TemplateList), TimingXml.TemplateList, [.. text.Templates.Select(WriteTemplate)])
            : null;
        XElement fresh = BuildListWriter.Write(entry, templates);
        return origin is null
            ? fresh
            : WithSource(TimingMerge.Merge(origin, BuildListWriter.Write(BuildListReader.Read(origin, TimingReadContext.Again, deep: false)!, null), fresh), origin);
    }

    private XElement WriteTemplate(ParagraphBuildTemplate template)
    {
        XElement effect = WriteNode(template.Effect);
        XElement? origin = template.ReadFrom;
        XElement fresh = TimingXml.Element("tmpl", TimingXml.Attribute("lvl", template.Level), TimingMerge.MergeItems(origin?.Element(TimingXml.NodeList), TimingXml.NodeList, [effect]));
        return origin is null
            ? fresh
            : WithSource(TimingMerge.Merge(origin, TimingXml.Element("tmpl", TimingXml.Attribute("lvl", TimingReadContext.Again.Unsigned(origin, "lvl"))), fresh), origin);
    }

    private static XElement WithSource(XElement written, XElement origin)
    {
        written.AddAnnotation(new TimingSource(origin));
        return written;
    }

    private static XElement? CommonOf(XElement? node)
    {
        return (node?.Element(TimingXml.CommonBehavior) ?? node?.Element(TimingXml.CommonMedia) ?? node)?.Element(TimingXml.CommonNode);
    }

    private int NumberOf(ColorSpec color)
    {
        if (!_colors.TryGetValue(color, out int number))
        {
            number = _colors.Count;
            _colors.Add(color, number);
        }

        return number;
    }

    private static HashSet<uint> ReferencesOf(TimeNode root)
    {
        var references = new HashSet<uint>();
        var pending = new Stack<TimeNode>();
        pending.Push(root);
        while (pending.TryPop(out TimeNode? node))
        {
            IEnumerable<TimeCondition> conditions = (node.Timing.StartConditionsOrNull ?? Enumerable.Empty<TimeCondition>()).Concat(node.Timing.EndConditionsOrNull ?? Enumerable.Empty<TimeCondition>());
            if (node.Timing.EndSync is { } endSync)
            {
                conditions = conditions.Append(endSync);
            }

            if (node is SequenceTimeNode sequence)
            {
                conditions = conditions.Concat(sequence.PreviousConditionsOrNull ?? Enumerable.Empty<TimeCondition>()).Concat(sequence.NextConditionsOrNull ?? Enumerable.Empty<TimeCondition>());
            }

            references.UnionWith(conditions.Select(static condition => condition.Target).OfType<TimeNodeReference>().Select(static reference => reference.TimeNodeId));
            foreach (TimeNode child in (node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).Concat(node.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()))
            {
                pending.Push(child);
            }
        }

        return references;
    }
}
