// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>What a time node writer needs to know about the page and the file.</summary>
internal interface ITimingTargets
{
    /// <summary>Finds the shape that a target names.</summary>
    /// <param name="id">The identifier in the model.</param>
    /// <param name="fileId">The identifier in the file.</param>
    /// <returns>The shape, or <see langword="null"/> when the file has none.</returns>
    Shape? FindShape(uint id, out uint fileId);

    /// <summary>Adds the sound of a sound target to the sounds of the file.</summary>
    /// <param name="name">The name.</param>
    /// <param name="sound">The audio, or <see langword="null"/>.</param>
    /// <returns>The identifier, or 0 when the file cannot hold the sound.</returns>
    uint AddSound(string? name, BlobId? sound);

    /// <summary>Gives the color that a page shows for a color without an entry in the scheme.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The color.</returns>
    Rgb24 Resolve(ColorSpec color);

    /// <summary>Takes a part of an animation that the records cannot hold.</summary>
    /// <param name="part">The name of the element or attribute.</param>
    void Lose(string part);
}

/// <summary>
/// Writes a timing tree as <c>ExtTimeNodeContainer</c> records with their build list ([MS-PPT] 2.8.15, 2.8.8), the inverse of
/// <see cref="Timing.ExtTimeNodeReader"/> and <see cref="Timing.BuildListReader"/> (FR-PPT-200, FR-PPT-204).
/// </summary>
/// <remarks>
/// <para>The input is the markup that the PPTX writer makes of the model, so both formats write one and the same tree. The order of the records and the values of unused fields are those of the
/// decks of PowerPoint in the corpus (4133 time nodes in five decks).</para>
/// <para>A behavior of a shape that is not in the file goes, and so does each node that has no child any more; PowerPoint and our reader drop a whole tree with a target that is not there.</para>
/// </remarks>
internal sealed class ExtTimeNodeWriter
{
    private const uint ParallelNode = 0;
    private const uint SequenceNode = 1;
    private const uint BehaviorNode = 3;
    private const uint MediaNode = 4;
    private const uint ShapeReference = 1;
    private const uint SoundReference = 2;
    private const uint WholeShape = 0;
    private const uint TextRange = 2;
    private const uint AudioPart = 3;
    private const uint VideoPart = 4;
    private const uint ChartPart = 5;
    private const uint Background = 6;
    private const uint AllText = 8;
    private const uint Nothing = uint.MaxValue;
    private const float DefaultVolume = 0.5f;

    private static readonly string?[] s_restarts = [null, "always", "whenNotActive", "never"];
    private static readonly string?[] s_fills = [null, "remove", "transition", "hold"];
    private static readonly string[] s_masterRelations = ["sameClick", "lastClick", "nextClick"];
    private static readonly string[] s_classes = ["entr", "exit", "emph", "path", "verb", "mediacall"];
    private static readonly string[] s_nodeTypes = ["clickEffect", "withEffect", "afterEffect", "mainSeq", "interactiveSeq", "clickPar", "withGroup", "afterGroup", "tmRoot"];
    private static readonly string[] s_events = ["onBegin", "onEnd", "begin", "end", "onClick", "onDblClick", "onMouseOver", "onMouseOut", "onNext", "onPrev", "onStopAudio"];
    private static readonly string[] s_runtimeNodes = ["first", "last", "all"];
    private static readonly string[] s_calcModes = ["discrete", "lin", "fmla"];
    private static readonly string[] s_valueTypes = ["str", "num", "clr"];
    private static readonly string[] s_commands = ["evt", "call", "verb"];
    private static readonly string[] s_colorSpaces = ["rgb", "hsl"];
    private static readonly string[] s_directions = ["cw", "ccw"];
    private static readonly string[] s_paragraphBuilds = ["allAtOnce", "p", "cust", "whole"];

    private readonly RecordWriter _writer;
    private readonly ITimingTargets _targets;
    private readonly Dictionary<string, uint> _numbers = new(StringComparer.Ordinal);

    private ExtTimeNodeWriter(RecordWriter writer, ITimingTargets targets)
    {
        _writer = writer;
        _targets = targets;
    }

    /// <summary>Writes the tree and the build list of a page.</summary>
    /// <param name="writer">The writer, in the <c>___PPT10</c> tag of the page.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="targets">Finds shapes and sounds, and takes the losses.</param>
    /// <returns><see langword="false"/> when nothing was written because no animation is left.</returns>
    internal static bool Write(RecordWriter writer, SlideTiming timing, ITimingTargets targets)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(targets);
        if (new TimingWriter().Write(timing) is not { } written)
        {
            return false;
        }

        XElement element = TimingXml.Copy(written);
        var self = new ExtTimeNodeWriter(writer, targets);
        self.Flatten(element);
        XElement? root = element.Element(TimingXml.NodeList)?.Elements().FirstOrDefault(static node => node.Name == TimingXml.P + "par");
        if (root is null || !self.Prune(root) || CommonOf(root)?.Element(TimingXml.ChildList) is not { HasElements: true })
        {
            return false;
        }

        self.Number(root);
        self.WriteNode(root, RecordType.TimeExtTimeNodeContainer);
        self.WriteBuilds(element.Element(TimingXml.BuildList));
        return true;
    }

    private static XElement? CommonOf(XElement node)
    {
        return (node.Element(TimingXml.CommonBehavior) ?? node.Element(TimingXml.CommonMedia) ?? node).Element(TimingXml.CommonNode);
    }

    private static string? Text(XElement element, string name)
    {
        return element.Attribute(name)?.Value;
    }

    private static int? Number(XElement element, string name)
    {
        return int.TryParse(Text(element, name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private static bool? Flag(XElement element, string name)
    {
        return Text(element, name) is { } text ? text is "1" or "true" : null;
    }

    // A time without an end is negative.
    private static int? Time(XElement element, string name)
    {
        return Text(element, name) is null ? null : Number(element, name) ?? -1;
    }

    // Newer markup stands beside the form for older versions, which is the one that the records can hold.
    private void Flatten(XElement element)
    {
        foreach (XElement alternate in element.Descendants().Where(static item => item.Name.LocalName == "AlternateContent").Reverse().ToArray())
        {
            XElement? choice = alternate.Elements().LastOrDefault(static item => item.Name.LocalName == "Fallback" && item.HasElements) ?? alternate.Elements().FirstOrDefault();
            _targets.Lose("AlternateContent");
            alternate.ReplaceWith(choice?.Elements().Select(TimingXml.Copy).ToArray() ?? []);
        }

        foreach (XElement extension in element.Descendants().Where(static item => item.Name.LocalName == "extLst").ToArray())
        {
            _targets.Lose("extLst");
            extension.Remove();
        }
    }

    // Takes out what names a shape that is not in the file, and what is empty then.
    private bool Prune(XElement node)
    {
        if (node.Name == TimingXml.P + "excl")
        {
            _targets.Lose("excl");
            node.Name = TimingXml.P + "par";
        }

        if (node.Element(TimingXml.CommonBehavior)?.Element(TimingXml.Target) is { } target && !HasTarget(target))
        {
            _targets.Lose("tgtEl");
            return false;
        }

        if (node.Element(TimingXml.CommonMedia) is { } media && (media.Element(TimingXml.Target) is not { } played || !HasTarget(played)))
        {
            _targets.Lose("tgtEl");
            return false;
        }

        bool hasTrigger = true;
        foreach (XElement condition in node.Elements().Concat(CommonOf(node)?.Elements() ?? []).Where(static list => list.Name.LocalName.EndsWith("CondLst", StringComparison.Ordinal))
            .SelectMany(static list => list.Elements()).ToArray())
        {
            if (condition.Element(TimingXml.Target) is { } trigger && !HasTarget(trigger))
            {
                _targets.Lose("cond");
                hasTrigger &= condition.Parent!.Name.LocalName is not ("stCondLst" or "nextCondLst");
                condition.Remove();
            }
        }

        if (!hasTrigger)
        {
            return false;
        }

        XElement? common = CommonOf(node);
        PruneList(common?.Element(TimingXml.SubNodeList));
        return PruneList(common?.Element(TimingXml.ChildList)) || node.Name != TimingXml.P + "par" || common?.Element(TimingXml.SubNodeList) is { HasElements: true };
    }

    private bool PruneList(XElement? list)
    {
        if (list is not { HasElements: true })
        {
            return list is null;
        }

        foreach (XElement child in list.Elements().ToArray())
        {
            if (!TimingXml.IsTimeNode(child.Name) || CommonOf(child) is null)
            {
                _targets.Lose(child.Name.LocalName);
                child.Remove();
            }
            else if (!Prune(child))
            {
                child.Remove();
            }
        }

        return list.HasElements;
    }

    private bool HasTarget(XElement target)
    {
        XElement? named = target.Elements().FirstOrDefault();
        return named is not null
            && (named.Name == TimingXml.P + "sldTgt"
                || (named.Name == TimingXml.SoundTarget && AddSound(named) != 0)
                || (TimingXml.NamesShape(named.Name, target.Name) && FindShape(named, out _) is not null));
    }

    private uint AddSound(XElement sound)
    {
        return _targets.AddSound(Text(sound, "name"), sound.Annotation<TimingValue>()?.Value as BlobId?);
    }

    private Shape? FindShape(XElement element, out uint fileId)
    {
        fileId = 0;
        return uint.TryParse(element.Attribute(TimingXml.ShapeId)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ? _targets.FindShape(id, out fileId) : null;
    }

    // The records name a time node by its place among the containers of the tree, which counts no sub-effects.
    private void Number(XElement root)
    {
        uint count = 0;
        Visit(root);

        void Visit(XElement node)
        {
            XElement common = CommonOf(node)!;
            count++;
            if (common.Attribute("id") is { } id)
            {
                _ = _numbers.TryAdd(id.Value, count);
            }

            foreach (XElement child in common.Element(TimingXml.ChildList)?.Elements() ?? [])
            {
                Visit(child);
            }
        }
    }

    private void CheckAttributes(XElement element, params ReadOnlySpan<string> known)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration && (attribute.Name.Namespace != XNamespace.None || !known.Contains(attribute.Name.LocalName)))
            {
                _targets.Lose(attribute.Name.LocalName);
            }
        }
    }

    private int IndexOf(ReadOnlySpan<string?> tokens, string? token)
    {
        int index = token is null ? -1 : tokens.IndexOf(token);
        if (index < 0 && token is not null)
        {
            _targets.Lose(token);
        }

        return index;
    }

    private void WriteNode(XElement node, RecordType type)
    {
        XElement common = CommonOf(node)!;
        bool isSubNode = type == RecordType.TimeSubEffectContainer;
        string kind = node.Name.LocalName;
        uint nodeType = kind switch { "par" => ParallelNode, "seq" => SequenceNode, "audio" or "video" => MediaNode, _ => BehaviorNode };
        XElement? media = node.Element(TimingXml.CommonMedia);
        CheckAttributes(
            common, "id", "presetID", "presetClass", "presetSubtype", "dur", "repeatCount", "repeatDur", "spd", "accel", "decel", "autoRev", "restart", "fill", "tmFilter", "evtFilter", "display",
            "masterRel", "grpId", "afterEffect", "nodeType", "nodePh");
        _writer.BeginContainer((ushort)type, instance: 1);
        WriteNodeAtom(common, nodeType);
        WriteNodeProperties(node, common, media, isSubNode);
        if (media?.Element(TimingXml.Target) is { } target)
        {
            CheckAttributes(node, "fullScrn");
            CheckAttributes(media, "vol", "mute", "numSld", "showWhenStopped");
            WriteTarget(target, kind == "video" ? VideoPart : AudioPart);
        }
        else if (nodeType == BehaviorNode)
        {
            WriteBehavior(node, kind);
        }

        WriteIteration(common.Element(TimingXml.P + "iterate"));
        if (nodeType == SequenceNode)
        {
            WriteSequence(node);
            WriteConditions(node.Element(TimingXml.P + "nextCondLst"), 3);
            WriteConditions(node.Element(TimingXml.P + "prevCondLst"), 4);
        }

        WriteConditions(common.Element(TimingXml.P + "stCondLst"), 1);
        WriteConditions(common.Element(TimingXml.P + "endCondLst"), 2);
        if (common.Element(TimingXml.P + "endSync") is { } endSync)
        {
            WriteCondition(endSync, 5);
        }

        WriteModifiers(common);
        foreach (XElement child in common.Element(TimingXml.SubNodeList)?.Elements() ?? [])
        {
            WriteNode(child, RecordType.TimeSubEffectContainer);
        }

        foreach (XElement child in common.Element(TimingXml.ChildList)?.Elements() ?? [])
        {
            WriteNode(child, RecordType.TimeExtTimeNodeContainer);
        }

        _writer.EndContainer();
    }

    private void WriteNodeAtom(XElement common, uint type)
    {
        // There is no value for a frozen node; it stays as a held one does.
        string? fillToken = Text(common, "fill");
        int fill = IndexOf(s_fills, fillToken == "freeze" ? "hold" : fillToken);
        int restart = IndexOf(s_restarts, Text(common, "restart"));
        int? duration = Time(common, "dur");
        _writer.BeginAtom((ushort)RecordType.TimeNode);
        _writer.WriteUInt32(0);
        _writer.WriteUInt32((uint)Math.Max(restart, 0));
        _writer.WriteUInt32(type);
        _writer.WriteUInt32((uint)Math.Max(fill, 0));
        _writer.WriteUInt32(0);
        _writer.WriteUInt32(0);
        _writer.WriteInt32(duration ?? 0);
        _writer.WriteUInt32((fill > 0 ? 1u : 0) | (restart > 0 ? 2u : 0) | 8 | (duration is null ? 0u : 16));
        _writer.EndAtom();
    }

    // The order in which PowerPoint writes the properties.
    private void WriteNodeProperties(XElement node, XElement common, XElement? media, bool isSubNode)
    {
        _writer.BeginContainer((ushort)RecordType.TimePropertyList);
        WriteFlag(0x0D, Flag(common, "afterEffect") == true ? true : null);
        WriteInteger(0x02, Flag(common, "display") == false ? 1 : null);

        // Says that the node belongs to an effect.
        WriteInteger(0x06, isSubNode ? 1 : null);
        WriteToken(0x05, s_masterRelations, Text(common, "masterRel"), 0);
        WriteString(0x10, Text(common, "tmFilter"));
        WriteString(0x11, Text(common, "evtFilter"));
        WriteToken(0x14, s_nodeTypes, Text(common, "nodeType"), 1);
        WriteInteger(0x09, Number(common, "presetID"));
        WriteInteger(0x0A, Number(common, "presetSubtype"));
        WriteToken(0x0B, s_classes, Text(common, "presetClass"), 1);
        WriteInteger(0x13, uint.TryParse(Text(common, "grpId"), NumberStyles.None, CultureInfo.InvariantCulture, out uint group) ? (int)group : null);
        WriteFlag(0x15, Flag(common, "nodePh") == true ? true : null);
        if (media is not null)
        {
            WriteInteger(0x0F, Number(media, "numSld"));
            WriteFlag(0x12, Flag(media, "showWhenStopped") == false ? true : null);
            WriteFlag(0x17, Flag(media, "mute") == true ? true : null);
            WriteNumber(0x16, Number(media, "vol") is { } volume ? volume / 100_000f : DefaultVolume);
            WriteFlag(0x1A, Flag(node, "fullScrn") == true ? true : null);
        }

        _writer.EndContainer();
    }

    private void WriteModifiers(XElement common)
    {
        WriteModifier(0, Time(common, "repeatCount"), 1000);
        WriteModifier(1, Time(common, "repeatDur"), 1);
        WriteModifier(2, Number(common, "spd"), 100_000);
        WriteModifier(3, Number(common, "accel"), 100_000);
        WriteModifier(4, Number(common, "decel"), 100_000);
        WriteModifier(5, Flag(common, "autoRev") == true ? 1 : null, 1);
    }

    private void WriteModifier(uint type, int? value, float unit)
    {
        if (value is { } number)
        {
            _writer.BeginAtom((ushort)RecordType.TimeModifier);
            _writer.WriteUInt32(type);
            WriteSingle(number < 0 && type < 2 ? float.MaxValue : number / unit);
            _writer.EndAtom();
        }
    }

    private void WriteIteration(XElement? iterate)
    {
        if (iterate is null)
        {
            return;
        }

        XElement? interval = iterate.Elements().FirstOrDefault();
        bool isBackwards = Flag(iterate, "backwards") == true;
        _writer.BeginAtom((ushort)RecordType.TimeIterateData);
        WriteSingle((interval is null ? 0 : Number(interval, "val") ?? 0) / 1000f);
        _writer.WriteUInt32((uint)Math.Max(0, IndexOf(TimingXml.IterationUnits, Text(iterate, "type"))));
        _writer.WriteUInt32(isBackwards ? 0u : 1);
        _writer.WriteUInt32(interval?.Name.LocalName == "tmPct" ? 1u : 0);
        _writer.WriteUInt32(isBackwards ? 15u : 14);
        _writer.EndAtom();
    }

    private void WriteSequence(XElement node)
    {
        bool? isConcurrent = Flag(node, "concurrent");
        string? next = Text(node, "nextAc");
        string? previous = Text(node, "prevAc");
        CheckAttributes(node, "concurrent", "nextAc", "prevAc");
        _writer.BeginAtom((ushort)RecordType.TimeSequenceData);
        _writer.WriteUInt32(isConcurrent == true ? 1u : 0);
        _writer.WriteUInt32(next == "seek" ? 1u : 0);
        _writer.WriteUInt32(previous == "skipTimed" ? 1u : 0);
        _writer.WriteUInt32(0);
        _writer.WriteUInt32((isConcurrent is null ? 0u : 1) | (next is null ? 0u : 2) | (previous is null ? 0u : 4));
        _writer.EndAtom();
    }

    private void WriteConditions(XElement? list, ushort instance)
    {
        foreach (XElement condition in list?.Elements() ?? [])
        {
            WriteCondition(condition, instance);
        }
    }

    private void WriteCondition(XElement condition, ushort instance)
    {
        XElement? named = condition.Elements().FirstOrDefault();
        uint kind = 0;
        uint id = 0;
        switch (named?.Name.LocalName)
        {
            case "tgtEl":
                kind = 1;
                break;
            case "tn" when _numbers.TryGetValue(Text(named, "val") ?? string.Empty, out uint number):
                (kind, id) = (2, number);
                break;
            case "rtn" when IndexOf(s_runtimeNodes, Text(named, "val")) is >= 0 and var runtime:
                (kind, id) = (3, (uint)runtime);
                break;
            case null:
                break;
            default:
                // The node that the condition waits for is not in the file.
                _targets.Lose("cond");
                return;
        }

        CheckAttributes(condition, "evt", "delay");
        _writer.BeginContainer((ushort)RecordType.TimeConditionContainer, instance);
        _writer.BeginAtom((ushort)RecordType.TimeCondition);
        _writer.WriteUInt32(kind);
        _writer.WriteUInt32((uint)(IndexOf(s_events, Text(condition, "evt")) + 1));
        _writer.WriteUInt32(id);
        _writer.WriteInt32(Time(condition, "delay") ?? 0);
        _writer.EndAtom();
        if (kind == 1)
        {
            WriteTarget(named!, WholeShape);
        }

        _writer.EndContainer();
    }

    private void WriteTarget(XElement target, uint part)
    {
        XElement? named = target.Elements().FirstOrDefault();
        if (named is null)
        {
            return;
        }

        _writer.BeginContainer((ushort)RecordType.TimeClientVisualElement);
        if (named.Name == TimingXml.P + "sldTgt")
        {
            _writer.BeginAtom((ushort)RecordType.VisualPageAtom);
            _writer.WriteUInt32(1);
            _writer.EndAtom();
        }
        else if (named.Name == TimingXml.SoundTarget)
        {
            WriteVisual(AudioPart, SoundReference, AddSound(named), Nothing, Nothing);
        }
        else if (FindShape(named, out uint id) is { } shape)
        {
            uint first = Nothing;
            uint second = Nothing;
            if (named.Name != TimingXml.ShapeTarget)
            {
                _targets.Lose(named.Name.LocalName);
            }
            else if (named.Elements().FirstOrDefault() is { } detail)
            {
                (part, first, second) = GetPart(detail, shape, part);
            }

            WriteVisual(part, ShapeReference, id, first, second);
        }

        _writer.EndContainer();
    }

    private void WriteVisual(uint part, uint reference, uint id, uint first, uint second)
    {
        _writer.BeginAtom((ushort)RecordType.VisualShapeAtom);
        _writer.WriteUInt32(part);
        _writer.WriteUInt32(reference);
        _writer.WriteUInt32(id);
        _writer.WriteUInt32(first);
        _writer.WriteUInt32(second);
        _writer.EndAtom();
    }

    private (uint Part, uint First, uint Second) GetPart(XElement detail, Shape shape, uint part)
    {
        switch (detail.Name.LocalName)
        {
            case "bg":
                return (Background, Nothing, Nothing);
            case "oleChartEl" when TimingXml.OleChartElements.IndexOf(Text(detail, "type") ?? string.Empty) is >= 0 and var kind:
                return (ChartPart, (uint)Math.Max(kind, 1), kind == 0 ? 0 : (uint)(Number(detail, "lvl") ?? 0) + 1);
            case "txEl" when detail.Elements().FirstOrDefault() is { } range
                && uint.TryParse(Text(range, "st"), NumberStyles.None, CultureInfo.InvariantCulture, out uint start)
                && uint.TryParse(Text(range, "end"), NumberStyles.None, CultureInfo.InvariantCulture, out uint end):
                if (range.Name.LocalName == "charRg")
                {
                    return start == Nothing ? (AllText, Nothing, Nothing) : (TextRange, start, end);
                }

                if (GetCharacters((shape as AutoShape)?.TextBody, start, end) is { } characters)
                {
                    return (TextRange, characters.Start, characters.End);
                }

                break;
            default:
                break;
        }

        _targets.Lose(detail.Name.LocalName);
        return (part, Nothing, Nothing);
    }

    // The characters of whole paragraphs, each with one for its end.
    private static (uint Start, uint End)? GetCharacters(TextBody? body, uint first, uint last)
    {
        if (body is null || first > last || last >= body.Paragraphs.Count)
        {
            return null;
        }

        int position = 0;
        int start = 0;
        for (int i = 0; i <= last; i++)
        {
            if (i == first)
            {
                start = position;
            }

            position += body.Paragraphs[i].Items.Sum(static item => item is Run run ? run.Text.Length : 1) + 1;
        }

        return ((uint)start, (uint)position);
    }

    private void WriteBehavior(XElement node, string kind)
    {
        XElement common = node.Element(TimingXml.CommonBehavior)!;
        switch (kind)
        {
            case "anim":
                WriteAnimate(node);
                break;
            case "animClr":
                WriteColor(node);
                break;
            case "animEffect":
                WriteEffect(node);
                break;
            case "animMotion":
                WriteMotion(node);
                break;
            case "animRot":
                WriteRotation(node);
                break;
            case "animScale":
                WriteScale(node);
                break;
            case "cmd":
                WriteCommand(node);
                break;
            default:
                WriteSet(node);
                break;
        }

        WriteBehaviorCommon(node, common, kind);
        _writer.EndContainer();
    }

    private void WriteBehaviorCommon(XElement node, XElement common, string kind)
    {
        CheckAttributes(common, "additive", "rctx", "override");
        XElement[] names = [.. common.Element(TimingXml.AttributeNameList)?.Elements() ?? []];
        string? additive = Text(common, "additive");
        if (additive is not (null or "base" or "sum" or "repl"))
        {
            _targets.Lose("additive");
            additive = null;
        }

        _writer.BeginContainer((ushort)RecordType.TimeBehaviorContainer);
        WriteNumbers(RecordType.TimeBehavior, (additive is null ? 0u : 1) | (names.Length > 0 ? 4u : 0), additive == "sum" ? 1u : 0, 0, 0);
        if (names.Length > 0 || kind == "animEffect")
        {
            _writer.BeginContainer((ushort)RecordType.TimeVariantList, instance: 1);
            foreach (XElement name in names)
            {
                WriteString(0, name.Value);
            }

            _writer.EndContainer();
        }

        XElement? center = node.Element(TimingXml.P + "rCtr");
        byte[] properties = ProgTagWriter.Capture(_writer.Reporter, list =>
        {
            var inner = new ExtTimeNodeWriter(list, _targets);
            inner.WriteString(1, kind == "animEffect" ? Text(node, "prLst") : null);
            inner.WriteString(2, Text(common, "rctx"));
            inner.WriteFlag(3, kind == "animMotion" && Text(node, "pathEditMode") is { } mode ? mode == "relative" : null);
            inner.WriteInteger(6, Text(common, "override") == "childStyle" ? 1 : null);
            if (kind == "animClr")
            {
                inner.WriteToken(4, s_colorSpaces, Text(node, "clrSpc"), 0);
                inner.WriteToken(5, s_directions, Text(node, "dir"), 0);
            }

            if (kind == "animMotion")
            {
                inner.WriteNumber(7, Number(node, "rAng") is { } angle ? angle / (float)Angle.UnitsPerDegree : null);
                inner.WriteNumber(8, center is null ? null : (Number(center, "x") ?? 0) / 1000f);
                inner.WriteNumber(9, center is null ? null : (Number(center, "y") ?? 0) / 1000f);
                inner.WriteString(10, Text(node, "ptsTypes"));
            }
        });
        if (properties.Length > 0)
        {
            _writer.BeginContainer((ushort)RecordType.TimePropertyList);
            for (int at = 0; at < properties.Length;)
            {
                int length = 8 + System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(properties.AsSpan(at + 4));
                _writer.WriteRecord(properties.AsSpan(at, length));
                at += length;
            }

            _writer.EndContainer();
        }

        if (common.Element(TimingXml.Target) is { } target)
        {
            WriteTarget(target, WholeShape);
        }

        _writer.EndContainer();
    }

    private void WriteAnimate(XElement node)
    {
        CheckAttributes(node, "by", "from", "to", "calcmode", "valueType");
        string? by = Text(node, "by");
        string? from = Text(node, "from");
        string? to = Text(node, "to");
        int mode = IndexOf(s_calcModes, Text(node, "calcmode"));
        int valueType = IndexOf(s_valueTypes, Text(node, "valueType"));
        XElement? frames = node.Element(TimingXml.KeyframeList);
        _writer.BeginContainer((ushort)RecordType.TimeAnimateBehaviorContainer);
        WriteNumbers(
            RecordType.TimeAnimateBehavior,
            mode < 0 ? 1u : (uint)mode,
            (by is null ? 0u : 1) | (from is null ? 0u : 2) | (to is null ? 0u : 4) | (mode < 0 ? 0u : 8) | (frames is null ? 0u : 16) | (valueType < 0 ? 0u : 32),
            valueType < 0 ? 1u : (uint)valueType);
        if (frames is not null)
        {
            _writer.BeginContainer((ushort)RecordType.TimeAnimationValueList);
            foreach (XElement frame in frames.Elements())
            {
                int? time = Number(frame, "tm");
                WriteNumbers(RecordType.TimeAnimationValue, time is { } position ? (uint)(int)Math.Clamp(Math.Round(position / 100.0), 0, 1000) : Nothing);
                WriteValue(0, frame.Element(TimingXml.P + "val"));
                WriteString(1, Text(frame, "fmla") ?? string.Empty);
            }

            _writer.EndContainer();
        }

        WriteString(1, by);
        WriteString(2, from);
        WriteString(3, to);
    }

    private void WriteValue(ushort instance, XElement? holder)
    {
        XElement? value = holder?.Elements().FirstOrDefault();
        switch (value?.Name.LocalName)
        {
            case "boolVal":
                WriteFlag(instance, Flag(value, "val") == true);
                break;
            case "intVal":
                WriteInteger(instance, Number(value, "val") ?? 0);
                break;
            case "fltVal":
                WriteNumber(instance, ParseSingle(value));
                break;
            case "strVal":
                WriteString(instance, Text(value, "val") ?? string.Empty);
                break;
            case "clrVal" when value.Element(TimingXml.Color)?.Annotation<TimingValue>()?.Value is ColorSpec color:
                (int slot, Rgb24 rgb) = GetColor(color);
                string text = string.Create(CultureInfo.InvariantCulture, $"#{rgb.R:x2}{rgb.G:x2}{rgb.B:x2}");
                WriteString(instance, slot < 0 ? text : string.Create(CultureInfo.InvariantCulture, $"{text} [{slot}]"));
                break;
            default:
                break;
        }
    }

    private static float ParseSingle(XElement value)
    {
        return float.TryParse(Text(value, "val"), NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : 0;
    }

    // The slot of the scheme, or -1 for a color that has none.
    private (int Slot, Rgb24 Color) GetColor(ColorSpec color)
    {
        if (color.Kind == ColorKind.Scheme)
        {
            if (color.Transforms.Count == 0 && Tables.ColorSchemeMap.TryGetIndex(color.Scheme, out int slot))
            {
                return (slot, _targets.Resolve(color));
            }

            _targets.Lose("schemeClr");
        }

        return (-1, _targets.Resolve(color));
    }

    private void WriteColor(XElement node)
    {
        CheckAttributes(node, "clrSpc", "dir");
        XElement? by = node.Element(TimingXml.P + "by")?.Elements().FirstOrDefault();
        ColorSpec? from = ColorOf("from");
        ColorSpec? to = ColorOf("to");
        _writer.BeginContainer((ushort)RecordType.TimeColorBehaviorContainer);
        _writer.BeginAtom((ushort)RecordType.TimeColorBehavior);
        _writer.WriteUInt32((by is null ? 0u : 1) | (from is null ? 0u : 2) | (to is null ? 0u : 4));
        bool isHue = by?.Name.LocalName == "hsl";
        _writer.WriteUInt32(isHue ? 1u : 0);
        _writer.WriteInt32(Component(isHue ? "h" : "r", isHue ? 360 * Angle.UnitsPerDegree : 100_000));
        _writer.WriteInt32(Component(isHue ? "s" : "g", 100_000));
        _writer.WriteInt32(Component(isHue ? "l" : "b", 100_000));
        WriteEnd(from);
        WriteEnd(to);
        _writer.EndAtom();

        ColorSpec? ColorOf(string name)
        {
            return node.Element(TimingXml.P + name)?.Element(TimingXml.Color)?.Annotation<TimingValue>()?.Value as ColorSpec;
        }

        int Component(string name, int whole)
        {
            return by is null ? 0 : (int)Math.Clamp(Math.Round((Number(by, name) ?? 0) * 255.0 / whole, MidpointRounding.AwayFromZero), -255, 255);
        }

        void WriteEnd(ColorSpec? color)
        {
            (int slot, Rgb24 rgb) = color is null ? (-1, default) : GetColor(color);
            _writer.WriteUInt32(slot >= 0 ? 2u : 0);
            _writer.WriteUInt32(slot >= 0 ? (uint)slot : rgb.R);
            _writer.WriteUInt32(slot >= 0 ? 0u : rgb.G);
            _writer.WriteUInt32(slot >= 0 ? 0u : rgb.B);
        }
    }

    private void WriteEffect(XElement node)
    {
        CheckAttributes(node, "transition", "filter", "prLst");
        string? transition = Text(node, "transition");
        if (transition == "none")
        {
            _targets.Lose("transition");
            transition = null;
        }

        string? filter = Text(node, "filter");
        XElement? progress = node.Element(TimingXml.P + "progress")?.Elements().FirstOrDefault();
        _writer.BeginContainer((ushort)RecordType.TimeEffectBehaviorContainer);
        WriteNumbers(RecordType.TimeEffectBehavior, (transition is null ? 0u : 1) | (filter is null ? 0u : 2) | (progress is null ? 0u : 4), transition == "out" ? 1u : 0);
        WriteString(1, filter);
        WriteNumber(2, progress is null ? null : ParseSingle(progress));
    }

    private void WriteMotion(XElement node)
    {
        CheckAttributes(node, "origin", "path", "pathEditMode", "rAng", "ptsTypes");
        string? origin = Text(node, "origin");
        string? path = Text(node, "path");
        _writer.BeginContainer((ushort)RecordType.TimeMotionBehaviorContainer);
        _writer.BeginAtom((ushort)RecordType.TimeMotionBehavior);
        WritePoints(
            node,
            (origin is null ? 0u : 8) | (path is null ? 0u : 16) | (node.Attribute("rAng") is null ? 0u : 64) | (node.Attribute("ptsTypes") is null ? 0u : 128));
        _writer.WriteUInt32(origin == "layout" ? 2u : 1);
        _writer.EndAtom();
        WriteString(1, path);
    }

    private void WriteScale(XElement node)
    {
        CheckAttributes(node, "zoomContents");
        bool? zooms = Flag(node, "zoomContents");
        _writer.BeginContainer((ushort)RecordType.TimeScaleBehaviorContainer);
        _writer.BeginAtom((ushort)RecordType.TimeScaleBehavior);
        WritePoints(node, zooms is null ? 0u : 8);
        _writer.WriteUInt32(zooms == false ? 0u : 1);
        _writer.EndAtom();
    }

    // A point that is not used has the value that PowerPoint gives it.
    private void WritePoints(XElement node, uint flags)
    {
        XElement? by = node.Element(TimingXml.P + "by");
        XElement? from = node.Element(TimingXml.P + "from");
        XElement? to = node.Element(TimingXml.P + "to");
        _writer.WriteUInt32(flags | (by is null ? 0u : 1) | (from is null ? 0u : 2) | (to is null ? 0u : 4));
        WritePoint(by, 100);
        WritePoint(from, 0);
        WritePoint(to, 100);

        void WritePoint(XElement? point, float standard)
        {
            WriteSingle(point is null ? standard : (Number(point, "x") ?? 0) / 1000f);
            WriteSingle(point is null ? standard : (Number(point, "y") ?? 0) / 1000f);
        }
    }

    private void WriteRotation(XElement node)
    {
        CheckAttributes(node, "by", "from", "to");
        int? by = Number(node, "by");
        int? from = Number(node, "from");
        int? to = Number(node, "to");
        _writer.BeginContainer((ushort)RecordType.TimeRotationBehaviorContainer);
        _writer.BeginAtom((ushort)RecordType.TimeRotationBehavior);
        _writer.WriteUInt32((by is null ? 0u : 1) | (from is null ? 0u : 2) | (to is null ? 0u : 4));
        WriteSingle(by is { } turn ? turn / (float)Angle.UnitsPerDegree : 360);
        WriteSingle((from ?? 0) / (float)Angle.UnitsPerDegree);
        WriteSingle(to is { } end ? end / (float)Angle.UnitsPerDegree : 360);
        _writer.WriteUInt32(0);
        _writer.EndAtom();
    }

    private void WriteSet(XElement node)
    {
        XElement? to = node.Element(TimingXml.P + "to");
        _writer.BeginContainer((ushort)RecordType.TimeSetBehaviorContainer);
        WriteNumbers(RecordType.TimeSetBehavior, to is null ? 0u : 1, 1);
        WriteValue(1, to);
    }

    private void WriteCommand(XElement node)
    {
        CheckAttributes(node, "type", "cmd");
        int type = IndexOf(s_commands, Text(node, "type"));
        string? command = Text(node, "cmd");
        _writer.BeginContainer((ushort)RecordType.TimeCommandBehaviorContainer);
        WriteNumbers(RecordType.TimeCommandBehavior, (type < 0 ? 0u : 1) | (command is null ? 0u : 2), (uint)Math.Max(type, 0));
        WriteString(1, command);
    }

    private void WriteBuilds(XElement? list)
    {
        XElement[] builds = [.. list?.Elements().Where(build => FindShape(build, out _) is not null) ?? []];
        if (builds.Length == 0)
        {
            return;
        }

        _writer.BeginContainer((ushort)RecordType.BuildList);
        foreach (XElement build in builds)
        {
            _ = FindShape(build, out uint id);
            switch (build.Name.LocalName)
            {
                case "bldP":
                    BeginBuild(build, RecordType.ParaBuild, 1, id);
                    WriteParagraphBuild(build);
                    break;
                case "bldDgm":
                    BeginBuild(build, RecordType.DiagramBuild, 3, id);
                    WriteNumbers(RecordType.DiagramBuildAtom, (uint)Math.Max(0, IndexOf(TimingXml.LegacyDiagramBuilds, Text(build, "bld"))));
                    break;
                default:
                    XElement? chart = build.Name.LocalName == "bldOleChart" ? build : build.Descendants(TimingXml.A + "bldChart").FirstOrDefault();
                    if (chart is null && build.Descendants().Any(static item => item.Name.LocalName == "bldDgm"))
                    {
                        _targets.Lose("bldDgm");
                    }

                    BeginBuild(build, RecordType.ChartBuild, 2, id);
                    _writer.BeginAtom((ushort)RecordType.ChartBuildAtom);
                    _writer.WriteUInt32(chart is null ? 0 : (uint)Math.Max(0, IndexOf(TimingXml.ChartBuilds, Text(chart, "bld"))));
                    _writer.WriteUInt32(chart is not null && (Flag(chart, "animBg") ?? chart != build) ? 1u : 0);
                    _writer.EndAtom();
                    break;
            }

            _writer.EndContainer();
        }

        _writer.EndContainer();
    }

    private void BeginBuild(XElement build, RecordType container, uint type, uint shapeId)
    {
        _writer.BeginContainer((ushort)container);
        _writer.BeginAtom((ushort)RecordType.BuildAtom);
        _writer.WriteUInt32(type);
        _writer.WriteUInt32(uint.TryParse(Text(build, "grpId"), NumberStyles.None, CultureInfo.InvariantCulture, out uint group) ? group : 0);
        _writer.WriteUInt32(shapeId);
        _writer.WriteByte(1);
        _writer.WriteByte(Flag(build, "uiExpand") == true ? (byte)1 : (byte)0);
        _writer.WriteUInt16(0);
        _writer.EndAtom();
    }

    private void WriteParagraphBuild(XElement build)
    {
        CheckAttributes(build, "spid", "grpId", "uiExpand", "build", "bldLvl", "animBg", "autoUpdateAnimBg", "rev", "advAuto");
        int kind = IndexOf(s_paragraphBuilds, Text(build, "build") ?? "whole");
        int? advance = Time(build, "advAuto");
        _writer.BeginAtom((ushort)RecordType.ParaBuildAtom, version: 1);
        _writer.WriteUInt32((uint)Math.Max(kind, 0));
        _writer.WriteUInt32((uint)Math.Max(Number(build, "bldLvl") ?? 1, 1));
        _writer.WriteByte(Flag(build, "animBg") == true ? (byte)1 : (byte)0);
        _writer.WriteByte(Flag(build, "rev") == true ? (byte)1 : (byte)0);
        _writer.WriteByte(Flag(build, "autoUpdateAnimBg") == false ? (byte)1 : (byte)0);
        _writer.WriteByte(advance is >= 0 ? (byte)1 : (byte)0);
        _writer.WriteInt32(advance is >= 0 ? advance.Value : 0);
        _writer.EndAtom();
        foreach (XElement template in build.Element(TimingXml.TemplateList)?.Elements() ?? [])
        {
            if (template.Element(TimingXml.NodeList)?.Elements().FirstOrDefault() is { } node && CommonOf(node) is not null && Prune(node))
            {
                WriteNumbers(RecordType.LevelInfoAtom, (uint)Math.Max(Number(template, "lvl") ?? 0, 0));
                WriteNode(node, RecordType.TimeExtTimeNodeContainer);
            }
        }
    }

    private void WriteNumbers(RecordType type, params ReadOnlySpan<uint> values)
    {
        _writer.BeginAtom((ushort)type);
        foreach (uint value in values)
        {
            _writer.WriteUInt32(value);
        }

        _writer.EndAtom();
    }

    private void WriteSingle(float value)
    {
        _writer.WriteUInt32(BitConverter.SingleToUInt32Bits(value));
    }

    private void WriteToken(ushort instance, string[] tokens, string? token, int offset)
    {
        int index = IndexOf(tokens, token);
        WriteInteger(instance, index < 0 ? null : index + offset);
    }

    private void WriteFlag(ushort instance, bool? value)
    {
        if (value is { } flag)
        {
            _writer.WriteAtom((ushort)RecordType.TimeVariant, [0, flag ? (byte)1 : (byte)0], instance: instance);
        }
    }

    private void WriteInteger(ushort instance, int? value)
    {
        if (value is { } number)
        {
            _writer.BeginAtom((ushort)RecordType.TimeVariant, instance: instance);
            _writer.WriteByte(1);
            _writer.WriteInt32(number);
            _writer.EndAtom();
        }
    }

    private void WriteNumber(ushort instance, float? value)
    {
        if (value is { } number)
        {
            _writer.BeginAtom((ushort)RecordType.TimeVariant, instance: instance);
            _writer.WriteByte(2);
            WriteSingle(number);
            _writer.EndAtom();
        }
    }

    private void WriteString(ushort instance, string? value)
    {
        if (value is not null)
        {
            _writer.BeginAtom((ushort)RecordType.TimeVariant, instance: instance);
            _writer.WriteByte(3);
            _writer.Write(System.Text.Encoding.Unicode.GetBytes(value + "\0"));
            _writer.EndAtom();
        }
    }
}
