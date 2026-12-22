// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Binary;

// Minor version 1 of the PSDL binary format (T03.14.05, FR-DLS-087, FR-DLS-086, docs/formats/psdl.md sections 5.6, 5.9 and 11): the sweep
// gradient as paint kind 7 and the composite operator of a layer as byte 40 of a 44-byte LAYERS record. The expected bytes are read off the
// format document; the decoder round-trips both to identical debug text and bytes and keeps reading files of minor version 0.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-087")]
[Requirement("FR-DLS-086")]
public sealed class PsdlRoundTripTests
{
    private const uint KindPaints = 11;
    private const uint KindGradientStops = 12;
    private const uint KindLayers = 18;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 0.5f);

    // ------------------------------------------------------------------ the encoder

    [TestMethod]
    public void ASweepGradient_IsPaintKind7OfAFileOfMinorVersion1()
    {
        var skew = new Matrix3x2(1f, 0.25f, -0.25f, 1f, 3f, 4f);
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(new SweepGradientPaint(new PointF(5f, 6f), -0f, 2.5f, stops, ExtendMode.Repeat, GradientSpace.LinearSrgb, AlphaInterpolation.Straight, skew)));

        byte[] file = Encode(builder.Build());

        // Header: PSDL, major 1, minor 1.
        Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4)));
        Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6)));

        // PAINTS: one record of 80 bytes (section 5.6).
        int paints = FindSection(file, KindPaints);
        Assert.AreEqual(1u, U32(file, paints));
        Assert.AreEqual(80u, U32(file, paints + 4));
        ReadOnlySpan<byte> r = file.AsSpan(paints + 8, 80);
        Assert.AreEqual((byte)7, r[0], "kind SweepGradient");
        Assert.AreEqual((byte)1, r[1], "extend Repeat");
        Assert.AreEqual((byte)1, r[2], "space LinearSrgb");
        Assert.AreEqual((byte)1, r[3], "alpha Straight");
        Assert.IsTrue(r[4..8].SequenceEqual(new byte[4]), "tile mode, alignment, tile source and the reserved byte are 0");
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(r[8..]), "stops_first");
        Assert.AreEqual(2u, BinaryPrimitives.ReadUInt32LittleEndian(r[12..]), "stops_count");
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(r[16..]), "ref");
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(r[20..]), "reserved");
        float[] transform = [1f, 0.25f, -0.25f, 1f, 3f, 4f];
        for (int i = 0; i < 6; i++)
        {
            Assert.AreEqual(BitConverter.SingleToUInt32Bits(transform[i]), BinaryPrimitives.ReadUInt32LittleEndian(r[(24 + (4 * i))..]), $"transform {i}");
        }

        Assert.AreEqual(BitConverter.SingleToUInt32Bits(5f), BinaryPrimitives.ReadUInt32LittleEndian(r[48..]), "g0: center x");
        Assert.AreEqual(BitConverter.SingleToUInt32Bits(6f), BinaryPrimitives.ReadUInt32LittleEndian(r[52..]), "g1: center y");
        Assert.AreEqual(0x8000_0000u, BinaryPrimitives.ReadUInt32LittleEndian(r[56..]), "g2: the start angle -0 keeps its sign");
        Assert.AreEqual(BitConverter.SingleToUInt32Bits(2.5f), BinaryPrimitives.ReadUInt32LittleEndian(r[60..]), "g3: end angle");
        Assert.IsTrue(r[64..80].SequenceEqual(new byte[16]), "g4 to g7 are 0");

        // GRADIENT_STOPS: two records of 20 bytes, offset then color.
        int stopSection = FindSection(file, KindGradientStops);
        Assert.AreEqual(2u, U32(file, stopSection));
        Assert.AreEqual(BitConverter.SingleToUInt32Bits(1f), U32(file, stopSection + 8 + 20));
        Assert.AreEqual(BitConverter.SingleToUInt32Bits(0.5f), U32(file, stopSection + 8 + 20 + 16));
    }

    [TestMethod]
    public void ACompositeOperator_IsByte40OfA44ByteLayerRecord_AndEverythingElseIsAsInVersion10()
    {
        CompositeOperator[] operators = [CompositeOperator.Xor, CompositeOperator.SourceOver, CompositeOperator.PlusLighter];
        byte[] withOperators = Encode(LayerList(operators));
        byte[] withoutOperators = Encode(LayerList([CompositeOperator.SourceOver, CompositeOperator.SourceOver, CompositeOperator.SourceOver]));

        Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(withOperators.AsSpan(6)));
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(withoutOperators.AsSpan(6)));
        int layers = FindSection(withOperators, KindLayers);
        int plainLayers = FindSection(withoutOperators, KindLayers);
        Assert.AreEqual(3u, U32(withOperators, layers));
        Assert.AreEqual(44u, U32(withOperators, layers + 4));
        Assert.AreEqual(40u, U32(withoutOperators, plainLayers + 4));
        byte[] expectedOperators = [11, 0, 12];
        for (int i = 0; i < 3; i++)
        {
            ReadOnlySpan<byte> record = withOperators.AsSpan(layers + 8 + (44 * i), 44);
            ReadOnlySpan<byte> plain = withoutOperators.AsSpan(plainLayers + 8 + (40 * i), 40);
            Assert.IsTrue(record[..40].SequenceEqual(plain), $"the first 40 bytes of layer {i} are those of version 1.0");
            Assert.AreEqual(expectedOperators[i], record[40], $"the composite operator of layer {i}");
            Assert.IsTrue(record[41..44].SequenceEqual(new byte[3]), $"the reserved bytes of layer {i}");
        }

        // Every other section is the same in both files.
        Dictionary<uint, byte[]> sections = Sections(withOperators);
        Dictionary<uint, byte[]> plainSections = Sections(withoutOperators);
        CollectionAssert.AreEquivalent(plainSections.Keys.ToArray(), sections.Keys.ToArray());
        foreach ((uint kind, byte[] body) in plainSections.Where(static s => s.Key != KindLayers))
        {
            CollectionAssert.AreEqual(body, sections[kind], $"section kind {kind}");
        }
    }

    [TestMethod]
    public void AListWithoutTheAdditions_IsAFileOfMinorVersion0_AndASweepAloneMakesTheLayersLonger()
    {
        byte[] plain = Encode(LayerList([CompositeOperator.SourceOver]));
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(builder.AddPath(Square()), builder.AddPaint(new SweepGradientPaint(new PointF(1f, 2f), 0f, 1f, GradientStops.Solid(s_red))));
        builder.PopLayer();
        byte[] sweep = Encode(builder.Build());

        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(6)));
        Assert.AreEqual(40u, U32(plain, FindSection(plain, KindLayers) + 4));

        // The stride of LAYERS follows the minor version of the file; a source-over layer stores 0.
        Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(sweep.AsSpan(6)));
        int layers = FindSection(sweep, KindLayers);
        Assert.AreEqual(44u, U32(sweep, layers + 4));
        Assert.AreEqual((byte)0, sweep[layers + 8 + 40]);
    }

    // ------------------------------------------------------------------ round trips

    [TestMethod]
    public void SweepGradientsAndEveryCompositeOperator_ReadBackToTheSameDebugTextAndBytes()
    {
        DisplayList original = SweepCompositeList();
        byte[] bytes = Encode(original);

        DisplayList read = PsdlReader.Read(bytes);

        Assert.AreEqual(DisplayListTextWriter.ToText(original), DisplayListTextWriter.ToText(read));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(original, read));
        CollectionAssert.AreEqual(bytes, Encode(read));
        CollectionAssert.AreEqual(original.Resources.Paints.AsSpan().ToArray(), read.Resources.Paints.AsSpan().ToArray());
        // The inner layer of each group has the operator; the outer, isolated layers are source-over.
        CompositeOperator[] composites = [.. LayersOf(read).Where(static layer => !layer.Isolated).Select(static layer => layer.Composite)];
        CollectionAssert.AreEqual(Enum.GetValues<CompositeOperator>(), composites);
    }

    [TestMethod]
    public void AFileOfMinorVersion0_StillReads_AndItsLayersAreSourceOver()
    {
        byte[] plain = Encode(LayerList([CompositeOperator.SourceOver, CompositeOperator.SourceOver]));
        byte[] relabelled = (byte[])plain.Clone();
        relabelled[6] = 1;

        DisplayList read = PsdlReader.Read(plain);
        DisplayList readAsMinor1 = PsdlReader.Read(relabelled);

        Assert.AreEqual(DisplayListTextWriter.ToText(LayerList([CompositeOperator.SourceOver, CompositeOperator.SourceOver])), DisplayListTextWriter.ToText(read));
        Assert.IsTrue(LayersOf(read).All(static layer => layer.Composite == CompositeOperator.SourceOver));

        // A 40-byte layer record means SourceOver in a file of any minor version.
        Assert.AreEqual(DisplayListTextWriter.ToText(read), DisplayListTextWriter.ToText(readAsMinor1));
        CollectionAssert.AreEqual(plain, Encode(readAsMinor1));
    }

    [TestMethod]
    public void ANewerMinorVersion_ReadsTheSweepAndTheOperator_AndALongerLayerRecordUpToItsKnownFields()
    {
        byte[] file = Encode(SweepCompositeList());
        byte[] newer = (byte[])file.Clone();
        newer[6] = 3;
        List<SectionData> sections = Split(file);
        int index = sections.FindIndex(static s => s.Kind == KindLayers);
        byte[] body = sections[index].Body;
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(body);
        var longer = new List<byte>();
        longer.AddRange(BitConverter.GetBytes((uint)count));
        longer.AddRange(BitConverter.GetBytes(48u));
        for (int i = 0; i < count; i++)
        {
            longer.AddRange(body.AsSpan(8 + (44 * i), 44).ToArray());
            longer.AddRange(new byte[4]);
        }

        sections[index] = sections[index] with { Body = [.. longer] };
        byte[] longerFile = Assemble(sections, 3);
        byte[] nonZero = (byte[])longerFile.Clone();
        int appended = FindSection(longerFile, KindLayers) + 8 + 44;
        nonZero[appended + 1] = 3;

        string expected = DisplayListTextWriter.ToText(SweepCompositeList());
        Assert.AreEqual(expected, DisplayListTextWriter.ToText(PsdlReader.Read(newer)));
        Assert.AreEqual(expected, DisplayListTextWriter.ToText(PsdlReader.Read(longerFile)));
        AssertRejected(nonZero, "Unsupported", appended + 1);
    }

    // ------------------------------------------------------------------ rejections

    [TestMethod]
    public void TheAdditions_InAFileOfMinorVersion0_AreMalformed()
    {
        byte[] sweep = Encode(SweepCompositeList());
        sweep[6] = 0;
        byte[] composite = Encode(LayerList([CompositeOperator.SourceOver, CompositeOperator.DestinationIn]));
        composite[6] = 0;

        // The first paint of the list is the first sweep gradient; the second layer has the operator.
        AssertRejected(sweep, "Malformed", FindSection(sweep, KindPaints) + 8);
        AssertRejected(composite, "Malformed", FindSection(composite, KindLayers) + 8 + 44 + 40);
    }

    [TestMethod]
    public void AnUnknownCompositeOperator_IsMalformedInMinorVersion1_AndUnsupportedInANewerOne()
    {
        byte[] current = Encode(LayerList([CompositeOperator.Xor]));
        int composite = FindSection(current, KindLayers) + 8 + 40;
        current[composite] = 13;
        byte[] newer = (byte[])current.Clone();
        newer[6] = 3;
        byte[] reserved = Encode(LayerList([CompositeOperator.Xor]));
        reserved[composite + 2] = 1;

        AssertRejected(current, "Malformed", composite);
        AssertRejected(newer, "Unsupported", composite);
        AssertRejected(reserved, "Malformed", composite + 2);
    }

    [TestMethod]
    public void AnUnknownPaintKind_IsMalformedInMinorVersion1_AndUnsupportedInANewerOne()
    {
        byte[] current = Encode(SweepCompositeList());
        int paint = FindSection(current, KindPaints) + 8;
        current[paint] = 8;
        byte[] newer = (byte[])current.Clone();
        newer[6] = 3;

        AssertRejected(current, "Malformed", paint);
        AssertRejected(newer, "Unsupported", paint);
    }

    [TestMethod]
    public void ADamagedSweepGradientRecord_IsMalformedAtItsField()
    {
        byte[] file = Encode(SweepCompositeList());
        int paint = FindSection(file, KindPaints) + 8;
        byte[] angle = (byte[])file.Clone();
        Put32(angle, paint + 56, BitConverter.SingleToUInt32Bits(float.NaN));
        byte[] unused = (byte[])file.Clone();
        unused[paint + 64] = 1;
        byte[] reference = (byte[])file.Clone();
        Put32(reference, paint + 16, 1);
        byte[] tileMode = (byte[])file.Clone();
        tileMode[paint + 4] = 1;
        byte[] extend = (byte[])file.Clone();
        extend[paint + 1] = 3;

        AssertRejected(angle, "Malformed", paint + 56);
        AssertRejected(unused, "Malformed", paint + 64);
        AssertRejected(reference, "Malformed", paint + 16);
        AssertRejected(tileMode, "Malformed", paint + 4);
        AssertRejected(extend, "Malformed", paint + 1);
    }

    [TestMethod]
    [Requirement("TR-DLS-004")]
    public void ChangingAnyByteOfAMinorVersion1File_EitherReadsOrThrowsInvalidDataException()
    {
        byte[] file = Encode(SweepCompositeList());
        int rejected = 0;
        foreach (byte change in new byte[] { 0x01, 0x80, 0xff })
        {
            for (int offset = 0; offset < file.Length; offset++)
            {
                byte[] damaged = (byte[])file.Clone();
                damaged[offset] ^= change;
                try
                {
                    PsdlReader.Read(damaged);
                }
                catch (InvalidDataException)
                {
                    rejected++;
                }
                catch (Exception e)
                {
                    Assert.Fail($"Changing byte {offset} by 0x{change:x2} threw {e.GetType().Name}: {e.Message}");
                }
            }
        }

        Assert.IsGreaterThan(file.Length, rejected);
        for (int length = 0; length < file.Length; length++)
        {
            byte[] truncated = file[..length];
            Assert.ThrowsExactly<InvalidDataException>(() => PsdlReader.Read(truncated), $"length {length}");
        }
    }

    // ------------------------------------------------------------------ lists

    // A sweep gradient per extend mode (one with a transform and a partial, reversed range), then one layer per composite operator in
    // the order of their values, each over a gradient backdrop inside an isolated group.
    private static DisplayList SweepCompositeList()
    {
        var builder = new DisplayListBuilder(new SizeF(400f, 300f));
        PathId square = builder.AddPath(Square());
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(0.5f, s_blue), new GradientStop(1f, s_red)]);
        PaintId pad = builder.AddPaint(new SweepGradientPaint(new PointF(25f, 25f), 0f, 2f * MathF.PI, stops));
        PaintId repeat = builder.AddPaint(new SweepGradientPaint(new PointF(25f, 25f), 0.7854f, 3.927f, stops, ExtendMode.Repeat, GradientSpace.LinearSrgb));
        PaintId reflect = builder.AddPaint(new SweepGradientPaint(new PointF(25f, 25f), 3.927f, -0.5f, stops, ExtendMode.Reflect, alphaInterpolation: AlphaInterpolation.Straight, transform: Matrix3x2.CreateScale(2f, 1f)));
        PaintId backdrop = builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(50f, 0f), stops));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        builder.FillPath(square, pad);
        builder.FillPath(square, repeat);
        builder.FillPath(square, reflect);
        foreach (CompositeOperator composite in Enum.GetValues<CompositeOperator>())
        {
            builder.PushLayer(new LayerParams(1f, isolated: true));
            builder.FillPath(square, backdrop);
            builder.PushLayer(new LayerParams(0.75f, composite: composite));
            builder.FillPath(square, red);
            builder.PopLayer();
            builder.PopLayer();
        }

        return builder.Build();
    }

    // One layer per operator, each over a filled square.
    private static DisplayList LayerList(CompositeOperator[] operators)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId square = builder.AddPath(Square());
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        for (int i = 0; i < operators.Length; i++)
        {
            builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply, i % 2 == 0, bounds: new RectangleF(0f, 0f, 50f + i, 50f), composite: operators[i]));
            builder.FillPath(square, red);
            builder.PopLayer();
        }

        return builder.Build();
    }

    // The parameters of every PushLayer command of the page stream, in stream order.
    private static List<LayerParams> LayersOf(DisplayList list)
    {
        var layers = new List<LayerParams>();
        foreach (Command command in list.Commands)
        {
            if (command.Opcode == Opcode.PushLayer)
            {
                layers.Add(command.AsPushLayer(list.Payloads).Parameters);
            }
        }

        return layers;
    }

    private static Path Square()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(50f, 0f)).LineTo(new Vector2(50f, 50f)).LineTo(new Vector2(0f, 50f)).Close().ToPath();
    }

    // ------------------------------------------------------------------ files

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static uint U32(byte[] file, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset));
    }

    private static void Put32(byte[] file, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset), value);
    }

    private static void AssertRejected(byte[] file, string errorClass, long offset)
    {
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => PsdlReader.Read(file));
        StringAssert.StartsWith(exception.Message, string.Create(CultureInfo.InvariantCulture, $"PSDL {errorClass} at byte offset {offset}: "));
    }

    // The offset of a section of a well-formed file, from its table entry (docs/formats/psdl.md section 2.2).
    private static int FindSection(byte[] file, uint kind)
    {
        foreach (SectionData section in Split(file))
        {
            if (section.Kind == kind)
            {
                return section.Offset;
            }
        }

        throw new AssertFailedException($"The file has no section of kind {kind}.");
    }

    private static Dictionary<uint, byte[]> Sections(byte[] file)
    {
        return Split(file).ToDictionary(static s => s.Kind, static s => s.Body);
    }

    private static List<SectionData> Split(byte[] file)
    {
        var sections = new List<SectionData>();
        int count = (int)U32(file, 12);
        for (int i = 0; i < count; i++)
        {
            int entry = 16 + (24 * i);
            uint kind = U32(file, entry);
            uint flags = U32(file, entry + 4);
            int offset = (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 8));
            int length = (int)BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(entry + 16));
            sections.Add(new SectionData(kind, flags, offset, file[offset..(offset + length)]));
        }

        return sections;
    }

    // Lays out a file by the rules of docs/formats/psdl.md section 2.3: the header, the table, then each section at the next multiple of 8.
    private static byte[] Assemble(IReadOnlyList<SectionData> sections, ushort minor)
    {
        var file = new List<byte>();
        file.AddRange("PSDL"u8.ToArray());
        file.AddRange(BitConverter.GetBytes((ushort)1));
        file.AddRange(BitConverter.GetBytes(minor));
        file.AddRange(BitConverter.GetBytes(0u));
        file.AddRange(BitConverter.GetBytes((uint)sections.Count));
        long offset = 16 + (24L * sections.Count);
        foreach (SectionData section in sections)
        {
            file.AddRange(BitConverter.GetBytes(section.Kind));
            file.AddRange(BitConverter.GetBytes(section.Flags));
            file.AddRange(BitConverter.GetBytes((ulong)offset));
            file.AddRange(BitConverter.GetBytes((ulong)section.Body.Length));
            offset = (offset + section.Body.Length + 7) / 8 * 8;
        }

        foreach (SectionData section in sections)
        {
            file.AddRange(section.Body);
            while (file.Count % 8 != 0)
            {
                file.Add(0);
            }
        }

        return [.. file];
    }

    private sealed record SectionData(uint Kind, uint Flags, int Offset, byte[] Body);
}
