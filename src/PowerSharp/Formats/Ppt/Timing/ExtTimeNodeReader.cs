// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Media;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>What the readers of the timing records of one page share.</summary>
/// <remarks>
/// The readers make the markup of a <c>p:timing</c> element whose colors and sounds are annotations, which is what a page keeps of a timing and what a copied page reads its timing
/// from, so <see cref="TimingReader"/> is the only place that builds the timing model.
/// </remarks>
internal sealed class TimeRecordContext(RecordReader reader, IReadOnlyDictionary<uint, Shape> shapes, PptSounds? sounds, TimingLimits limits)
{
    private int _colors;

    /// <summary>Gets the reader of the records.</summary>
    internal RecordReader Reader { get; } = reader;

    /// <summary>Gets the limits of a timing.</summary>
    internal TimingLimits Limits { get; } = limits;

    /// <summary>Gets what makes the tree invalid (FR-PPT-204), or <see langword="null"/>.</summary>
    internal string? Failure { get; private set; }

    /// <summary>Gets the offset of the record that <see cref="Failure"/> is about.</summary>
    internal long FailureOffset { get; private set; }

    /// <summary>Gets or sets the number of time nodes that were read, with sub-effects and templates.</summary>
    internal int TotalCount { get; set; }

    /// <summary>Gets or sets the number of time nodes in the numbering. It is also the ID of the last one, because the records name nodes by their place.</summary>
    internal uint NodeCount { get; set; }

    /// <summary>Notes that the tree is invalid. The first reason counts.</summary>
    /// <param name="record">The record.</param>
    /// <param name="reason">The reason.</param>
    internal void Fail(in RecordEntry record, string reason)
    {
        if (Failure is null)
        {
            Failure = reason;
            FailureOffset = record.Offset;
        }
    }

    /// <summary>Finds a shape of the page.</summary>
    /// <param name="shapeId">The identifier of the drawing.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    internal Shape? FindShape(uint shapeId)
    {
        return shapes.TryGetValue(shapeId, out Shape? shape) && shape.HasId ? shape : null;
    }

    /// <summary>Makes the target of a sound.</summary>
    /// <param name="soundIdRef">The number of the sound.</param>
    /// <returns>The element; without audio it stands for no target.</returns>
    internal XElement CreateSound(uint soundIdRef)
    {
        XElement element = TimingXml.Element("sndTgt", TimingXml.Attribute("name", sounds?.GetName(soundIdRef)));
        if (sounds?.GetBlob(soundIdRef) is { } audio)
        {
            element.AddAnnotation(new TimingValue(audio));
        }

        return element;
    }

    /// <summary>Makes the stand-in for a color.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The element.</returns>
    internal XElement CreateColor(ColorSpec color)
    {
        return TimingXml.ColorPlaceholder(color, _colors++);
    }

    /// <summary>Finds the first child record of a type.</summary>
    /// <param name="container">The container.</param>
    /// <param name="type">The type.</param>
    /// <returns>The record, or <see langword="null"/>.</returns>
    internal RecordEntry? Find(in RecordEntry container, RecordType type)
    {
        foreach (RecordEntry child in Reader.Children(container))
        {
            if (child.Header.Type == (ushort)type)
            {
                return child;
            }
        }

        return null;
    }
}

/// <summary>A value of a time property ([MS-PPT] 2.8.79 to 2.8.83).</summary>
internal readonly record struct TimeVariant(object? Value)
{
    private const int TypeBool = 0;
    private const int TypeInt = 1;
    private const int TypeFloat = 2;
    private const int TypeString = 3;

    /// <summary>Gets the text, or <see langword="null"/> for a value of another type.</summary>
    internal string? Text => Value as string;

    /// <summary>Gets the whole number, or <see langword="null"/> for a value of another type.</summary>
    internal int? Integer => Value as int?;

    /// <summary>Gets the number, or <see langword="null"/> for a value of another type or one that is not finite.</summary>
    internal float? Number => Value is float number && float.IsFinite(number) ? number : null;

    /// <summary>Gets the flag, or <see langword="null"/> for a value of another type.</summary>
    internal bool? Flag => Value as bool?;

    /// <summary>Reads a value.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="record">The record.</param>
    /// <returns>The value; empty for a record that is too short or has an unknown type.</returns>
    internal static TimeVariant Read(RecordReader reader, in RecordEntry record)
    {
        if (!reader.TryGetBody(record, 1, out ReadOnlySequence<byte> body))
        {
            return default;
        }

        byte type = body.Slice(0, 1).ToArray()[0];
        ReadOnlySequence<byte> value = body.Slice(1);
        return type switch
        {
            TypeBool when value.Length >= 1 => new TimeVariant(value.ToArray()[0] != 0),
            TypeInt when value.Length >= sizeof(int) => new TimeVariant((int)DocumentReports.ReadUInt32(value, 0)),
            TypeFloat when value.Length >= sizeof(float) => new TimeVariant(TimeAtom.ToSingle(DocumentReports.ReadUInt32(value, 0))),
            TypeString => new TimeVariant(ReadText(value)),
            _ => default,
        };
    }

    // The text ends at the first NUL, which PowerPoint writes. A character that XML cannot hold cannot be in a formula or a name.
    private static string ReadText(in ReadOnlySequence<byte> bytes)
    {
        string text = System.Text.Encoding.Unicode.GetString(bytes.Slice(0, bytes.Length & ~1L).ToArray());
        int end = text.IndexOf('\0', StringComparison.Ordinal);
        return Pptx.Mapping.HyperlinkMapper.XmlSafe(end < 0 ? text : text[..end]);
    }
}

/// <summary>The fields of an atom of 32-bit values.</summary>
internal readonly struct TimeAtom(ReadOnlySequence<byte> body)
{
    /// <summary>Reads an atom.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="record">The record, or <see langword="null"/>.</param>
    /// <param name="length">The least number of bytes.</param>
    /// <param name="atom">The atom.</param>
    /// <returns>Whether the atom is there and long enough.</returns>
    internal static bool TryRead(RecordReader reader, in RecordEntry? record, int length, out TimeAtom atom)
    {
        bool isRead = false;
        ReadOnlySequence<byte> body = default;
        if (record is { } entry)
        {
            isRead = reader.TryGetBody(entry, length, out body);
        }

        atom = new TimeAtom(body);
        return isRead;
    }

    internal static float ToSingle(uint bits)
    {
        return BitConverter.UInt32BitsToSingle(bits);
    }

    internal uint UInt32(int offset)
    {
        return DocumentReports.ReadUInt32(body, offset);
    }

    internal int Int32(int offset)
    {
        return (int)UInt32(offset);
    }

    /// <summary>Reads a floating-point number and multiplies it.</summary>
    /// <param name="offset">The offset.</param>
    /// <param name="factor">The factor to the unit of the markup.</param>
    /// <returns>The rounded product, within the range of a 32-bit integer.</returns>
    internal int Scaled(int offset, double factor)
    {
        return Scale(ToSingle(UInt32(offset)), factor);
    }

    internal static int Scale(float value, double factor)
    {
        // The single-precision number stands for a short decimal one: 0.8 is 80000 thousandths of a percent and not 80000.001.
        double product = float.IsFinite(value) ? (double)(decimal)Math.Clamp(value, -1e9f, 1e9f) * factor : 0;
        return (int)Math.Clamp(Math.Round(product, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);
    }

    internal byte Byte(int offset)
    {
        return (byte)(UInt32(offset & ~3) >> (8 * (offset & 3)));
    }
}

/// <summary>
/// Reads the extended timing tree of a page, the <c>ExtTimeNodeContainer</c> records of PowerPoint 2002 and later (FR-PPT-200, FR-PPT-204, T22.14.01), into the markup of
/// <c>p:timing</c>.
/// </summary>
/// <remarks>
/// <para>
/// Nodes have no identifiers in the file; a condition names a node by its place in the order of the records, so the nodes get consecutive IDs in that order, which is what PowerPoint
/// does when it converts the file.
/// </para>
/// <para>
/// Three details follow the files that PowerPoint writes where the text of [MS-PPT] 10.1 says something else: the instance of a condition record is 1 for begin, 2 for end, 3 for
/// next, 4 for previous and 5 for the end synchronization, the values of modifiers and iterations are floating-point numbers, and the property for the relation to the
/// master node is 0 for the same click and 2 for the next click.
/// </para>
/// </remarks>
internal static class ExtTimeNodeReader
{
    // The records of a behavior and of what is around the tree have to fit below the greatest depth of records, which stops the load.
    private const int MaxNodeDepth = 48;
    private const int NodeAtomLength = 32;
    private const int TypeParallel = 0;
    private const int TypeSequence = 1;
    private const int TypeBehavior = 3;
    private const int TypeMedia = 4;
    private const int RepeatForever = -1;
    private const float DefaultVolume = 0.5f;

    private static readonly string?[] s_restarts = [null, "always", "whenNotActive", "never"];
    private static readonly string?[] s_fills = [null, "remove", "transition", "hold", "remove"];
    private static readonly string[] s_masterRelations = ["sameClick", "lastClick", "nextClick"];
    private static readonly string[] s_classes = ["entr", "exit", "emph", "path", "verb", "mediacall"];
    private static readonly string[] s_nodeTypes = ["clickEffect", "withEffect", "afterEffect", "mainSeq", "interactiveSeq", "clickPar", "withGroup", "afterGroup", "tmRoot"];
    private static readonly string[] s_events = ["onBegin", "onEnd", "begin", "end", "onClick", "onDblClick", "onMouseOver", "onMouseOut", "onNext", "onPrev", "onStopAudio"];
    private static readonly string[] s_runtimeNodes = ["first", "last", "all"];
    private static readonly string[] s_iterations = ["el", "wd", "lt"];

    /// <summary>Reads a time node with everything inside it.</summary>
    /// <param name="context">What the readers share. A tree that is not valid is noted there.</param>
    /// <param name="record">The <c>ExtTimeNodeContainer</c> or <c>SubEffectContainer</c>.</param>
    /// <param name="depth">The number of time nodes around it.</param>
    /// <param name="isSubEffect">Whether the node is a sub-effect or a part of one. Those have no place in the numbering, so nothing can refer to them.</param>
    /// <returns>The element of the time node, or <see langword="null"/> when the tree is not valid.</returns>
    internal static XElement? Read(TimeRecordContext context, in RecordEntry record, int depth = 0, bool isSubEffect = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (depth >= Math.Min(context.Limits.MaxDepth, MaxNodeDepth) || ++context.TotalCount > context.Limits.MaxNodes)
        {
            context.Fail(record, "more time nodes than the limits allow");
            return null;
        }

        RecordReader reader = context.Reader;
        if (!TimeAtom.TryRead(reader, context.Find(record, RecordType.TimeNode), NodeAtomLength, out TimeAtom atom))
        {
            context.Fail(record, "time node without its atom");
            return null;
        }

        XElement common = TimingXml.Element("cTn", isSubEffect ? null : TimingXml.Attribute("id", ++context.NodeCount));
        uint flags = atom.UInt32(28);
        SetFields(common, atom, flags);
        var media = new MediaProperties();
        var lists = new Conditions();
        var children = new List<XElement>();
        var subNodes = new List<XElement>();
        XElement? iterate = null;
        XElement? behavior = null;
        RecordEntry? target = null;
        RecordEntry? sequence = null;
        foreach (RecordEntry child in reader.Children(record))
        {
            switch ((RecordType)child.Header.Type)
            {
                case RecordType.TimePropertyList:
                    ReadProperties(context, child, common, media);
                    break;
                case RecordType.TimeModifier:
                    ReadModifier(reader, child, common);
                    break;
                case RecordType.TimeIterateData:
                    iterate ??= ReadIteration(reader, child);
                    break;
                case RecordType.TimeSequenceData:
                    sequence ??= child;
                    break;
                case RecordType.TimeConditionContainer:
                    ReadCondition(context, child, lists);
                    break;
                case RecordType.TimeClientVisualElement:
                    target ??= child;
                    break;
                case RecordType.TimeSubEffectContainer:
                    Add(subNodes, Read(context, child, depth + 1, isSubEffect: true));
                    break;
                case RecordType.TimeExtTimeNodeContainer:
                    Add(children, Read(context, child, depth + 1, isSubEffect));
                    break;
                default:
                    behavior ??= TimeBehaviorReaders.Read(context, child, common);
                    break;
            }

            if (context.Failure is not null)
            {
                return null;
            }
        }

        common.Add(
            List("stCondLst", lists.Begin),
            List("endCondLst", lists.End),
            lists.EndSync,
            iterate,
            List("childTnLst", children),
            List("subTnLst", subNodes));
        switch ((flags & 8) != 0 ? atom.Int32(8) : TypeParallel)
        {
            case TypeParallel:
                return TimingXml.Element("par", common);
            case TypeSequence:
                XElement element = TimingXml.Element("seq", common, List("prevCondLst", lists.Previous), List("nextCondLst", lists.Next));
                SetSequence(reader, sequence, element);
                return element;
            case TypeBehavior when behavior is not null:
                return behavior;
            case TypeMedia when target is { } played:
                return CreateMedia(context, played, common, media);
            default:
                context.Fail(record, "time node of an unknown type");
                return null;
        }
    }

    private static void Add(List<XElement> nodes, XElement? node)
    {
        if (node is not null)
        {
            nodes.Add(node);
        }
    }

    private static XElement? List(string name, List<XElement> items)
    {
        return items.Count == 0 ? null : TimingXml.Element(name, items.ToArray());
    }

    private static string? Token(string?[] tokens, int index)
    {
        return (uint)index < (uint)tokens.Length ? tokens[index] : null;
    }

    private static void SetFields(XElement common, TimeAtom atom, uint flags)
    {
        if ((flags & 1) != 0)
        {
            common.SetAttributeValue("fill", Token(s_fills, atom.Int32(12)));
        }

        if ((flags & 2) != 0)
        {
            common.SetAttributeValue("restart", Token(s_restarts, atom.Int32(4)));
        }

        if ((flags & 16) != 0)
        {
            common.SetAttributeValue("dur", Time(atom.Int32(24)));
        }
    }

    // A negative time has no end.
    private static string Time(int milliseconds)
    {
        return milliseconds < 0 ? "indefinite" : milliseconds.ToString(CultureInfo.InvariantCulture);
    }

    // The properties by their identifier (TimePropertyID4TimeNode).
    private static void ReadProperties(TimeRecordContext context, in RecordEntry list, XElement common, MediaProperties media)
    {
        foreach (RecordEntry record in context.Reader.Children(list))
        {
            if (record.Header.Type != (ushort)RecordType.TimeVariant)
            {
                continue;
            }

            var value = TimeVariant.Read(context.Reader, record);
            switch (record.Header.Instance)
            {
                case 0x02 when value.Integer is { } display and not 0:
                    common.SetAttributeValue("display", "0");
                    break;
                case 0x05 when value.Integer is { } relation:
                    common.SetAttributeValue("masterRel", Token(s_masterRelations, relation));
                    break;
                case 0x09:
                    common.SetAttributeValue("presetID", Text(value.Integer));
                    break;
                case 0x0A:
                    common.SetAttributeValue("presetSubtype", Text(value.Integer));
                    break;
                case 0x0B when value.Integer is { } effectClass:
                    common.SetAttributeValue("presetClass", Token(s_classes, effectClass - 1));
                    break;
                case 0x0D when value.Flag == true:
                    common.SetAttributeValue("afterEffect", "1");
                    break;
                case 0x0F when value.Integer is > 0:
                    media.Slides = value.Integer;
                    break;
                case 0x10:
                    common.SetAttributeValue("tmFilter", value.Text);
                    break;
                case 0x11:
                    common.SetAttributeValue("evtFilter", value.Text);
                    break;
                case 0x12:
                    media.HidesWhenStopped = value.Flag;
                    break;
                case 0x13 when value.Integer is { } group:
                    common.SetAttributeValue("grpId", ((uint)group).ToString(CultureInfo.InvariantCulture));
                    break;
                case 0x14 when value.Integer is { } nodeType:
                    common.SetAttributeValue("nodeType", Token(s_nodeTypes, nodeType - 1));
                    break;
                case 0x15 when value.Flag == true:
                    common.SetAttributeValue("nodePh", "1");
                    break;
                case 0x16 when value.Number is >= 0 and <= 1 and not DefaultVolume:
                    media.Volume = TimeAtom.Scale(value.Number.Value, 100_000);
                    break;
                case 0x17:
                    media.IsMuted = value.Flag;
                    break;
                case 0x1A:
                    media.IsFullScreen = value.Flag;
                    break;
                default:
                    break;
            }
        }
    }

    private static string? Text(int? value)
    {
        return value?.ToString(CultureInfo.InvariantCulture);
    }

    // Values that change nothing are in the files of PowerPoint, and its conversion leaves them out.
    private static void ReadModifier(RecordReader reader, in RecordEntry record, XElement common)
    {
        if (!TimeAtom.TryRead(reader, record, 8, out TimeAtom atom) || TimeAtom.ToSingle(atom.UInt32(4)) is not (> 0 and var value))
        {
            return;
        }

        switch (atom.UInt32(0))
        {
            case 0 when value != 1:
                common.SetAttributeValue("repeatCount", Time(value > int.MaxValue / 1000 ? RepeatForever : TimeAtom.Scale(value, 1000)));
                break;
            case 1:
                common.SetAttributeValue("repeatDur", Time(value > int.MaxValue ? RepeatForever : TimeAtom.Scale(value, 1)));
                break;
            case 2:
                common.SetAttributeValue("spd", Text(TimeAtom.Scale(value, 100_000)));
                break;
            case 3:
                common.SetAttributeValue("accel", Text(TimeAtom.Scale(Math.Min(value, 1), 100_000)));
                break;
            case 4:
                common.SetAttributeValue("decel", Text(TimeAtom.Scale(Math.Min(value, 1), 100_000)));
                break;
            case 5:
                common.SetAttributeValue("autoRev", "1");
                break;
            default:
                break;
        }
    }

    private static XElement? ReadIteration(RecordReader reader, in RecordEntry record)
    {
        if (!TimeAtom.TryRead(reader, record, 20, out TimeAtom atom))
        {
            return null;
        }

        uint flags = atom.UInt32(16);
        bool isPercentage = (flags & 8) != 0 && atom.UInt32(12) == 1;
        int interval = (flags & 4) != 0 ? Math.Max(0, atom.Scaled(0, 1000)) : 0;
        return TimingXml.Element(
            "iterate",
            TimingXml.Attribute("type", (flags & 2) != 0 ? Token(s_iterations, atom.Int32(4)) : null),
            TimingXml.Attribute("backwards", (flags & 1) != 0 && atom.UInt32(8) == 0 ? "1" : null),
            TimingXml.Element(isPercentage ? "tmPct" : "tmAbs", TimingXml.Attribute("val", interval)));
    }

    private static void SetSequence(RecordReader reader, in RecordEntry? record, XElement element)
    {
        if (!TimeAtom.TryRead(reader, record, 20, out TimeAtom atom))
        {
            return;
        }

        uint flags = atom.UInt32(16);
        if ((flags & 1) != 0)
        {
            element.SetAttributeValue("concurrent", atom.UInt32(0) != 0 ? "1" : "0");
        }

        if ((flags & 4) != 0)
        {
            element.SetAttributeValue("prevAc", atom.UInt32(8) == 1 ? "skipTimed" : "none");
        }

        if ((flags & 2) != 0)
        {
            element.SetAttributeValue("nextAc", atom.UInt32(4) == 1 ? "seek" : "none");
        }
    }

    private static void ReadCondition(TimeRecordContext context, in RecordEntry record, Conditions lists)
    {
        if (!TimeAtom.TryRead(context.Reader, context.Find(record, RecordType.TimeCondition), 16, out TimeAtom atom))
        {
            return;
        }

        object? target = null;
        switch (atom.UInt32(0))
        {
            case 1 when context.Find(record, RecordType.TimeClientVisualElement) is { } element:
                target = TimeBehaviorReaders.ReadTarget(context, element);
                break;
            case 2:
                target = TimingXml.Element("tn", TimingXml.Attribute("val", atom.UInt32(8)));
                break;
            case 3:
                target = TimingXml.Element("rtn", TimingXml.Attribute("val", Token(s_runtimeNodes, atom.Int32(8))));
                break;
            default:
                break;
        }

        int instance = record.Header.Instance;
        XElement condition = TimingXml.Element(
            instance == 5 ? "endSync" : "cond",
            TimingXml.Attribute("evt", Token(s_events, atom.Int32(4) - 1)),
            TimingXml.Attribute("delay", Time(atom.Int32(12))),
            target);
        switch (instance)
        {
            case 1:
                lists.Begin.Add(condition);
                break;
            case 2:
                lists.End.Add(condition);
                break;
            case 3:
                lists.Next.Add(condition);
                break;
            case 4:
                lists.Previous.Add(condition);
                break;
            case 5:
                lists.EndSync ??= condition;
                break;
            default:
                break;
        }
    }

    private static XElement CreateMedia(TimeRecordContext context, in RecordEntry target, XElement common, MediaProperties media)
    {
        bool isVideo = TimeBehaviorReaders.IsVideo(context.Reader, target);
        return TimingXml.Element(
            isVideo ? "video" : "audio",
            isVideo ? TimingXml.Attribute("fullScrn", media.IsFullScreen == true ? true : null) : null,
            TimingXml.Element(
                "cMediaNode",
                TimingXml.Attribute("vol", media.Volume),
                TimingXml.Attribute("mute", media.IsMuted == true ? true : null),
                TimingXml.Attribute("numSld", media.Slides),
                TimingXml.Attribute("showWhenStopped", media.HidesWhenStopped == true ? false : null),
                common,
                TimeBehaviorReaders.ReadTarget(context, target)));
    }

    private sealed class Conditions
    {
        internal List<XElement> Begin { get; } = [];

        internal List<XElement> End { get; } = [];

        internal List<XElement> Next { get; } = [];

        internal List<XElement> Previous { get; } = [];

        internal XElement? EndSync { get; set; }
    }

    private sealed class MediaProperties
    {
        internal int? Slides { get; set; }

        internal int? Volume { get; set; }

        internal bool? HidesWhenStopped { get; set; }

        internal bool? IsMuted { get; set; }

        internal bool? IsFullScreen { get; set; }
    }
}
