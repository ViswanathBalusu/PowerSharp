// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>
/// One slide with a drawing that a test writes record by record, read by the drawing readers into a new presentation (S22.08 to S22.11). The type
/// numbers and layouts are literals from [MS-ODRAW] 2.2 and [MS-PPT] 2.7, never taken from the code under test.
/// </summary>
internal sealed class DrawingFixture : IPptShapeSink
{
    internal const uint GroupFlag = 0x001;
    internal const uint ChildFlag = 0x002;
    internal const uint PatriarchFlag = 0x004;
    internal const uint DeletedFlag = 0x008;
    internal const uint OleFlag = 0x010;
    internal const uint HaveMasterFlag = 0x020;
    internal const uint FlipHFlag = 0x040;
    internal const uint FlipVFlag = 0x080;
    internal const uint ConnectorFlag = 0x100;
    internal const uint HaveAnchorFlag = 0x200;
    internal const uint BackgroundFlag = 0x400;
    internal const uint HaveTypeFlag = 0x800;

    private DrawingFixture(byte[] groupRecords, byte[] drawing, ResourceLimits? limits, byte[]? pictures)
    {
        byte[] document = PptRecords.Container(PptRecords.DocumentType, 0, PptRecords.Container(0x040B, 0, PptRecords.Container(0xF000, 0, groupRecords)));
        File = new PptDocumentFile(document, (2, PptRecords.Container(PptRecords.SlideType, 0, PptRecords.Container(0x040C, 0, drawing))));
        Presentation = Presentation.Create();
        var builder = new PptLoadReportBuilder(DocumentFormat.Ppt, true);
        RecordEntry root = Find(File.Reader, 0, PptRecords.DocumentType);
        var sources = new BlipSources(
            Presentation,
            File.Reporter,
            PptLimits.From(limits ?? ResourceLimits.Server),
            () => pictures is null ? null : new MemoryStream(pictures, false),
            builder);
        Group = DrawingGroup.Read(File.Reader, DrawingReader.Find(File.Reader, root, RecordType.DrawingGroup), sources);
        Slide = Presentation.Slides.Add(Presentation.Masters[0].Layouts[0]);
        foreach (Shape shape in Slide.Shapes.Shapes.ToArray())
        {
            _ = Slide.Shapes.Shapes.Remove(shape);
        }

        Result = new DrawingReader(Group).Read(File.Reader, Find(File.Reader, root.EndOffset, PptRecords.SlideType), Slide, this);
        Report = builder.Build();
    }

    public PptDocumentFile File { get; }

    public Presentation Presentation { get; }

    public DrawingGroup Group { get; }

    public Slide Slide { get; }

    public DrawingResult Result { get; }

    public ConversionReport Report { get; }

    public List<PptShapeContext> Contexts { get; } = [];

    public string[] Codes => File.Codes;

    /// <summary>The top-level shapes of the slide.</summary>
    public Shape[] Shapes => [.. Slide.Shapes.Shapes];

    /// <summary>Reads a slide with some shapes.</summary>
    public static DrawingFixture Load(params byte[][] shapes)
    {
        return new DrawingFixture(DrawingGroupAtom(), Drawing(shapes), null, null);
    }

    /// <summary>Reads a slide with other records in the drawing group: the store of pictures, property tables and colors.</summary>
    public static DrawingFixture LoadWith(byte[] groupRecords, byte[] drawing, ResourceLimits? limits = null, byte[]? pictures = null)
    {
        return new DrawingFixture(groupRecords, drawing, limits, pictures);
    }

    /// <summary>Reads the formatting of one shape that is no placeholder.</summary>
    public static AutoShape Auto(ushort type, params (ushort Id, object Value)[] properties)
    {
        return (AutoShape)Load(Shape(type, properties)).Shapes[0];
    }

    /// <summary>What the mappers of fills, lines and effects get for a shape.</summary>
    public static ShapeFormatContext Format(ushort type, bool isPlaceholder, params (ushort Id, object Value)[] properties)
    {
        DrawingFixture fixture = Load(Shape(type, properties));
        return new ShapeFormatContext(fixture.Contexts[0].Properties, type, isPlaceholder, fixture.Group.Blips, fixture.File.Reporter);
    }

    public void OnShape(in PptShapeContext context)
    {
        Contexts.Add(context);
    }

    /// <summary><c>OfficeArtFDGGBlock</c> with one cluster.</summary>
    public static byte[] DrawingGroupAtom()
    {
        return PptRecords.Atom(0xF006, PptRecords.U32(2060, 2, 3, 1, 1, 12));
    }

    /// <summary><c>OfficeArtDgContainer</c>: the header, the patriarch with the shapes, and the records behind it.</summary>
    public static byte[] Drawing(byte[][] shapes, params byte[][] behind)
    {
        return PptRecords.Container(
            0xF002,
            0,
            [
                PptRecords.Atom(0xF008, PptRecords.U32((uint)shapes.Length + 1, 2059), 1),
                PptRecords.Container(0xF003, 0, [ShapeRecord(0, 2048, PatriarchFlag | GroupFlag, [], PptRecords.Record(0xF009, 1, 0, new byte[16])), .. shapes]),
                .. behind,
            ]);
    }

    /// <summary>A shape with an anchor of 100 × 50 points at (10, 20) points.</summary>
    public static byte[] Shape(ushort type, params (ushort Id, object Value)[] properties)
    {
        return ShapeRecord(type, 2049, HaveAnchorFlag | HaveTypeFlag, properties, Anchor(80, 160, 880, 560));
    }

    /// <summary><c>OfficeArtSpContainer</c>.</summary>
    public static byte[] ShapeRecord(ushort type, uint id, uint flags, (ushort Id, object Value)[] properties, params byte[][] more)
    {
        return PptRecords.Container(
            0xF004,
            0,
            [PptRecords.Record(0xF00A, 2, type, PptRecords.U32(id, flags)), .. properties.Length == 0 ? Array.Empty<byte[]>() : [Table(0xF00B, properties)], .. more]);
    }

    /// <summary>A property table; a value is a number, or bytes for a complex property.</summary>
    public static byte[] Table(ushort recordType, params (ushort Id, object Value)[] properties)
    {
        var entries = new List<byte>();
        var complex = new List<byte>();
        foreach ((ushort id, object value) in properties)
        {
            byte[] entry = new byte[6];
            byte[]? data = value as byte[];
            BinaryPrimitives.WriteUInt16LittleEndian(entry, (ushort)(data is null ? id : id | 0x8000));
            uint number = data is not null ? (uint)data.Length : value is uint u ? u : unchecked((uint)(int)value);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(2), number);
            entries.AddRange(entry);
            complex.AddRange(data ?? []);
        }

        return PptRecords.Record(recordType, 3, (ushort)properties.Length, [.. entries, .. complex]);
    }

    /// <summary>A client anchor with four 16-bit numbers, in the order top, left, right, bottom ([MS-PPT] 2.12.8).</summary>
    public static byte[] Anchor(int left, int top, int right, int bottom)
    {
        byte[] bytes = new byte[8];
        int index = 0;
        foreach (int value in (int[])[top, left, right, bottom])
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(index++ * 2), (short)value);
        }

        return PptRecords.Atom(0xF010, bytes);
    }

    /// <summary>A client anchor with four 32-bit numbers ([MS-PPT] 2.12.7).</summary>
    public static byte[] LargeAnchor(int left, int top, int right, int bottom)
    {
        return PptRecords.Atom(0xF010, Numbers(top, left, right, bottom));
    }

    /// <summary><c>OfficeArtChildAnchor</c>.</summary>
    public static byte[] ChildAnchor(int left, int top, int right, int bottom)
    {
        return PptRecords.Atom(0xF00F, Numbers(left, top, right, bottom));
    }

    /// <summary><c>OfficeArtFSPGR</c>, the coordinate space of a group.</summary>
    public static byte[] Space(int left, int top, int right, int bottom)
    {
        return PptRecords.Record(0xF009, 1, 0, Numbers(left, top, right, bottom));
    }

    /// <summary><c>OfficeArtClientData</c>.</summary>
    public static byte[] ClientData(params byte[][] children)
    {
        return PptRecords.Container(0xF011, 0, children);
    }

    /// <summary>A <c>PlaceholderAtom</c> in client data.</summary>
    public static byte[] Placeholder(uint position, byte placement)
    {
        return ClientData(PptRecords.Atom(0x0BC3, [.. PptRecords.U32(position), placement, 0, 0, 0]));
    }

    /// <summary>An empty <c>OfficeArtClientTextbox</c>.</summary>
    public static byte[] Textbox()
    {
        return PptRecords.Container(0xF00D, 0);
    }

    /// <summary>A complex string with its ending zero.</summary>
    public static byte[] Text(string text)
    {
        return Encoding.Unicode.GetBytes(text + "\0");
    }

    /// <summary>An <c>IMsoArray</c>.</summary>
    public static byte[] Array16(int count, int elementSize, byte[] elements)
    {
        byte[] bytes = new byte[6 + elements.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)count);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)count);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)elementSize);
        elements.CopyTo(bytes, 6);
        return bytes;
    }

    /// <summary>The bytes of 32-bit numbers.</summary>
    public static byte[] Numbers(params int[] values)
    {
        return PptRecords.U32([.. values.Select(static v => unchecked((uint)v))]);
    }

    /// <summary>A number with 16 fractional bits.</summary>
    public static int Fixed(double value)
    {
        return (int)Math.Round(value * 65536);
    }

    private static RecordEntry Find(RecordReader reader, long offset, ushort type)
    {
        foreach (RecordEntry record in reader.Walk(offset, reader.Length))
        {
            Assert.AreEqual(type, record.Header.Type);
            return record;
        }

        throw new InvalidOperationException("The record is missing.");
    }
}
