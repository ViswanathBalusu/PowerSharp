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

    // The groups whose shape got a fill or a line after its effect.
    private readonly HashSet<(uint? Shape, uint? Group)> _shown = [];
    private HashSet<uint>? _references;
    private TimeNode? _referencesFrom;

    // What is written of a timing that was read from a TimingDocument, or null when all of it is.
    private readonly TimingPatch? _patch;

    /// <summary>Initializes a writer that makes whole elements.</summary>
    public TimingWriter()
    {
    }

    /// <summary>Initializes a writer that makes the parts of a patch.</summary>
    /// <param name="patch">The patch, which gives a place for every node of the file.</param>
    /// <param name="root">The root of the timing.</param>
    public TimingWriter(TimingPatch patch, TimeNode root)
    {
        _patch = patch;
        _referencesFrom = root;
    }

    /// <summary>Gets whether a shape got a fill or a line after one of the written effects, which its build entry has to say.</summary>
    public bool HasShown => _shown.Count > 0;

    /// <summary>Makes the element of a timing unless the timing is what was read.</summary>
    /// <param name="timing">The timing.</param>
    /// <param name="loaded">What it was read from.</param>
    /// <param name="written">The element as <see cref="Write"/> makes it, or <see langword="null"/> when the result is <see langword="false"/>.</param>
    /// <returns><see langword="false"/> when writing the timing would change nothing but the form.</returns>
    public static bool TryWriteChanged(SlideTiming timing, LoadedTiming loaded, out XElement? written)
    {
        written = null;
        if (timing.IsReadOnly)
        {
            return false;
        }

        // Most often the merge gives back what was read, and then the timing need not be read and written again to compare it.
        var writer = new TimingWriter();
        XElement? now = writer.Write(timing);
        if (now is not null && (TimingXml.IsSameMarkup(now, loaded.Element) || XNode.DeepEquals(now, writer.Write(TimingReader.ReadElement(new LoadedTiming(null, loaded.Element, loaded.Requires), TimingReadContext.Again)))))
        {
            return false;
        }

        written = now;
        return true;
    }

    /// <summary>Makes the element of a timing.</summary>
    /// <param name="timing">The timing, which is not read-only.</param>
    /// <returns>The <c>p:timing</c> with placeholders, or <see langword="null"/> for a new timing that is empty (SR-ANI-003).</returns>
    public XElement? Write(SlideTiming timing)
    {
        XElement? origin = timing.Loaded?.Element;
        ParallelTimeNode? root = timing.HasRoot ? timing.Root : null;
        _references = root is null ? [] : ReferencesOf(root);
        foreach (ParagraphBuildTemplate template in (timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).OfType<ParagraphBuild>().SelectMany(static build => build.Templates))
        {
            _references.UnionWith(ReferencesOf(template.Effect));
        }

        _shown.Clear();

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

    /// <summary>Copies a node with what is below it. The copy belongs to no timing yet; it gets IDs of its own there, and conditions on nodes inside it follow them.</summary>
    /// <typeparam name="T">The type of the node.</typeparam>
    /// <param name="node">The node.</param>
    /// <returns>The copy.</returns>
    public static T Copy<T>(T node)
        where T : TimeNode
    {
        // The markup carries the audio and the colors, and what the model does not know.
        var writer = new TimingWriter { _referencesFrom = node };
        return (T)TimeNodeReader.Read(new TimingElement(writer.WriteNode(node)), TimingReadContext.Again)!;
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

    /// <summary>Writes a node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The element, or a place of the patch.</returns>
    public XElement WriteNode(TimeNode node)
    {
        return _patch?.TryPlace(node) ?? WriteNode(node, node.ReadFrom);
    }

    /// <summary>Writes a node into the element that it was read from.</summary>
    /// <param name="node">The node.</param>
    /// <param name="source">The element, or <see langword="null"/>.</param>
    /// <returns>The element.</returns>
    public XElement WriteNode(TimeNode node, XElement? source)
    {
        XElement? common = CommonOf(source);
        XElement? children = WriteList(common?.Element(TimingXml.ChildList), TimingXml.ChildList, node.ChildrenOrNull);
        XElement? subNodes = WriteList(common?.Element(TimingXml.SubNodeList), TimingXml.SubNodeList, node.SubNodesOrNull);

        // A node that the file has without an ID gets one in the model; it is written only where a condition needs it. PowerPoint gives none to the sounds and the after-effects of an effect.
        bool hasId = node.Timing.HasId && (common?.Attribute("id") is not null || IsReferenced(node.Timing.Id) || (common is null && (node.Parent as TimeNode)?.SubNodesOrNull?.Contains(node) != true));
        XElement fresh = TimeNodeWriter.Write(node, hasId, [children, subNodes], NumberOf);
        if (TimingMaintenance.IsMarkOutOfDate(node, out bool hasBackground) && CommonOf(fresh) is { } marked)
        {
            marked.SetAttributeValue("nodePh", null);
            XElement? conditions = marked.Element(TimingXml.P + "endCondLst");
            conditions?.Elements().Where(static condition => condition.Attribute("evt")?.Value == "begin").Remove();
            if (conditions?.HasElements == false)
            {
                conditions.Remove();
            }

            if (hasBackground)
            {
                _ = _shown.Add((EffectNodes.ShapeOf(node), node.Timing.GroupId));
            }
        }

        if (source is not { } origin)
        {
            return fresh;
        }

        TimeNode before = TimeNodeReader.Read(new TimingElement(origin), TimingReadContext.Again, deep: false)!;
        return WithSource(TimingMerge.Merge(origin, TimeNodeWriter.Write(before, before.Timing.HasId, [], NumberOf), fresh), origin);
    }

    private XElement? WriteList(XElement? origin, XName name, TimeNodeList? nodes)
    {
        return TimingMerge.MergeItems(origin, name, [.. (nodes ?? Enumerable.Empty<TimeNode>()).Select(WriteNode)]);
    }

    private XElement WriteBuild(BuildEntry entry)
    {
        return WriteBuild(entry, entry.ReadFrom);
    }

    /// <summary>Writes a build entry into the element that it was read from.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="origin">The element, or <see langword="null"/>.</param>
    /// <returns>The element.</returns>
    public XElement WriteBuild(BuildEntry entry, XElement? origin)
    {
        XElement? templates = entry is ParagraphBuild text
            ? TimingMerge.MergeItems(origin?.Element(TimingXml.TemplateList), TimingXml.TemplateList, [.. text.Templates.Select(WriteTemplate)])
            : null;
        XElement fresh = BuildListWriter.Write(entry, templates);
        if (entry is ParagraphBuild { AnimateBackground: null, AutoUpdateBackground: not false } && _shown.Contains((entry.ShapeId, entry.GroupId)))
        {
            fresh.SetAttributeValue("animBg", "1");
        }

        return origin is null
            ? fresh
            : WithSource(TimingMerge.Merge(origin, BuildListWriter.Write(BuildListReader.Read(new TimingElement(origin), TimingReadContext.Again, deep: false)!, null), fresh), origin);
    }

    private XElement WriteTemplate(ParagraphBuildTemplate template)
    {
        XElement effect = WriteNode(template.Effect);
        XElement? origin = template.ReadFrom;
        XElement fresh = TimingXml.Element("tmpl", TimingXml.Attribute("lvl", template.Level), TimingMerge.MergeItems(origin?.Element(TimingXml.NodeList), TimingXml.NodeList, [effect]));
        return origin is null
            ? fresh
            : WithSource(TimingMerge.Merge(origin, TimingXml.Element("tmpl", TimingXml.Attribute("lvl", TimingReadContext.Again.Unsigned(new TimingElement(origin), TimingAttributes.Lvl))), fresh), origin);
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

    private bool IsReferenced(uint id)
    {
        _references ??= ReferencesOf(_referencesFrom!);
        return _references.Contains(id);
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
