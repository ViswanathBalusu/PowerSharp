// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>
/// The records of animations and transitions ([MS-PPT] 2.6 and 2.8), written byte by byte, and the markup that a page has after a deck with them was loaded and
/// saved as PPTX.
/// </summary>
internal static class TimeRecords
{
    internal const uint SlideId = 256;
    internal const uint ShapeId = 2050;
    internal const int ParallelNode = 0;
    internal const int SequenceNode = 1;
    internal const int BehaviorType = 3;
    internal const int MediaNode = 4;

    private const uint Nothing = uint.MaxValue;

    /// <summary>An <c>ExtTimeNodeContainer</c>; fields that are <see langword="null"/> are marked as unused.</summary>
    internal static byte[] Node(int type, uint? fill, uint? restart, int? duration, params byte[][] children)
    {
        return PptRecords.Container(0xF144, 1, [NodeAtom(type, fill, restart, duration), .. children]);
    }

    /// <summary>A <c>TimeNodeAtom</c>.</summary>
    internal static byte[] NodeAtom(int type, uint? fill, uint? restart, int? duration)
    {
        uint flags = (fill is null ? 0u : 1) | (restart is null ? 0u : 2) | 8 | (duration is null ? 0u : 16);
        return PptRecords.Atom(0xF127, PptRecords.U32(0, restart ?? 0, (uint)type, fill ?? 0, 0, 0, (uint)(duration ?? 0), flags));
    }

    /// <summary>The root of a tree.</summary>
    internal static byte[] Root(params byte[][] children)
    {
        return Node(ParallelNode, null, 3, -1, [PropertyList(Integer(0x14, 9)), .. children]);
    }

    internal static byte[] Integer(ushort instance, int value)
    {
        return PptRecords.Atom(0xF142, [1, .. PptRecords.U32((uint)value)], instance);
    }

    internal static byte[] Number(ushort instance, float value)
    {
        return PptRecords.Atom(0xF142, [2, .. PptRecords.U32(BitConverter.SingleToUInt32Bits(value))], instance);
    }

    internal static byte[] Flag(ushort instance, bool value)
    {
        return PptRecords.Atom(0xF142, [0, value ? (byte)1 : (byte)0], instance);
    }

    internal static byte[] String(ushort instance, string value)
    {
        return PptRecords.Atom(0xF142, [3, .. Encoding.Unicode.GetBytes(value + "\0")], instance);
    }

    internal static byte[] PropertyList(params byte[][] values)
    {
        return PptRecords.Container(0xF13D, 0, values);
    }

    internal static byte[] Modifier(uint type, float value)
    {
        return PptRecords.Atom(0xF129, PptRecords.U32(type, BitConverter.SingleToUInt32Bits(value)));
    }

    /// <summary>A <c>TimeConditionContainer</c>.</summary>
    internal static byte[] Condition(ushort list, uint trigger, uint triggerEvent, uint id, int delay, byte[]? target = null)
    {
        return PptRecords.Container(0xF125, list, PptRecords.Atom(0xF128, PptRecords.U32(trigger, triggerEvent, id, (uint)delay)), target ?? []);
    }

    /// <summary>A <c>ClientVisualElementContainer</c> for a shape or a part of it.</summary>
    internal static byte[] Target(uint id = ShapeId, uint part = 0, uint reference = 1, uint first = Nothing, uint second = Nothing)
    {
        return PptRecords.Container(0xF13C, 0, PptRecords.Atom(0x2AFB, PptRecords.U32(part, reference, id, first, second)));
    }

    /// <summary>The same for the page.</summary>
    internal static byte[] PageTarget()
    {
        return PptRecords.Container(0xF13C, 0, PptRecords.Atom(0x2B01, PptRecords.U32(0)));
    }

    /// <summary>A time node with a behavior.</summary>
    internal static byte[] BehaviorNode(ushort container, ushort atom, byte[] body, byte[] target, string[]? names = null, byte[][]? properties = null, params byte[][] values)
    {
        byte[] common = PptRecords.Container(
            0xF12A,
            0,
            PptRecords.Atom(0xF133, PptRecords.U32(names is null ? 0u : 4, 0, 0, 0)),
            names is null ? [] : PptRecords.Container(0xF13E, 1, [.. names.Select(static name => String(0, name))]),
            properties is null ? [] : PropertyList(properties),
            target);
        return Node(BehaviorType, null, null, 500, PptRecords.Container(container, 0, [PptRecords.Atom(atom, body), .. values, common]));
    }

    /// <summary>The program tag of PowerPoint 2002 with its records.</summary>
    internal static byte[] Tag(params byte[][] records)
    {
        return PptRecords.Container(
            0x1388, 0, PptRecords.Container(0x138A, 0, PptRecords.CString(0, "___PPT10"), PptRecords.Atom(0x138B, PptRecords.Join(records))));
    }

    internal static byte[] Builds(params byte[][] builds)
    {
        return PptRecords.Container(0x2B02, 0, builds);
    }

    /// <summary>A build container with its <c>BuildAtom</c>.</summary>
    internal static byte[] Build(ushort container, uint type, uint shapeId, uint buildId, bool isExpanded, params byte[][] children)
    {
        return PptRecords.Container(
            container, 0, [PptRecords.Atom(0x2B03, [.. PptRecords.U32(type, buildId, shapeId), 0, isExpanded ? (byte)1 : (byte)0, 0, 0]), .. children]);
    }

    /// <summary>The settings of PowerPoint 97: an <c>AnimationInfoContainer</c>.</summary>
    internal static byte[] Settings(
        byte effect,
        byte direction = 0,
        byte build = 1,
        uint flags = 0x4000,
        int delay = 0,
        short order = 1,
        byte after = 0,
        byte unit = 0,
        uint dim = 0x07000000,
        uint sound = 0,
        ushort slides = 1,
        byte verb = 0)
    {
        return PptRecords.Container(0x1014, 0, PptRecords.Record(0x0FF1, 1, 0, SettingsBody(effect, direction, build, flags, delay, order, after, unit, dim, sound, slides, verb)));
    }

    internal static byte[] SettingsBody(
        byte effect,
        byte direction = 0,
        byte build = 1,
        uint flags = 0x4000,
        int delay = 0,
        short order = 1,
        byte after = 0,
        byte unit = 0,
        uint dim = 0x07000000,
        uint sound = 0,
        ushort slides = 1,
        byte verb = 0)
    {
        return new ByteWriter().U32(dim, flags, sound, (uint)delay).U16(order, slides).U8(build, effect, direction, after, unit, verb, 0, 0).ToArray();
    }

    /// <summary>A rectangle with paragraphs.</summary>
    internal static byte[] Shape(uint id = ShapeId, byte[]? settings = null, string text = "One\rTwo")
    {
        return PptDeck.Shape(id, 100, 100, 900, 500, text: [PptText.Header(4), PptText.Bytes(text)], clientData: settings);
    }

    /// <summary>A deck of one slide.</summary>
    internal static PptDeck Deck(byte[][] shapes, params byte[][] slideRecords)
    {
        var deck = new PptDeck();
        deck.AddSlide(SlideId, PptDeck.SlideAtom(16, PptDeck.MasterId, 7), null, [PptDeck.Drawing(shapes), .. slideRecords]);
        return deck;
    }

    /// <summary>Saves a presentation as PPTX and gets an element of a part.</summary>
    internal static XElement? Saved(Presentation presentation, string element, string part = "ppt/slides/slide1.xml")
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var zip = new ZipArchive(stream);
        using Stream content = zip.GetEntry(part)!.Open();
        return XDocument.Load(content).Descendants().FirstOrDefault(candidate => candidate.Name.LocalName == element);
    }

    /// <summary>Writes an element without namespaces, with the attributes as they are or sorted by name.</summary>
    internal static string Markup(XElement? element, bool sorted = false)
    {
        if (element is null)
        {
            return "none";
        }

        var text = new StringBuilder();
        Append(text, element, sorted);
        return text.ToString();
    }

    private static void Append(StringBuilder text, XElement element, bool sorted)
    {
        _ = text.Append(CultureInfo.InvariantCulture, $"<{element.Name.LocalName}");
        IEnumerable<XAttribute> attributes = element.Attributes().Where(static a => !a.IsNamespaceDeclaration);
        foreach (XAttribute attribute in sorted ? attributes.OrderBy(static a => a.Name.LocalName, StringComparer.Ordinal) : attributes)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {attribute.Name.LocalName}='{attribute.Value}'");
        }

        if (!element.HasElements && element.Value.Length == 0)
        {
            _ = text.Append("/>");
            return;
        }

        _ = text.Append('>');
        foreach (XNode node in element.Nodes())
        {
            if (node is XElement child)
            {
                Append(text, child, sorted);
            }
            else if (node is XText value)
            {
                _ = text.Append(value.Value);
            }
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"</{element.Name.LocalName}>");
    }
}
