// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The property tables (T22.08.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OfficeArtPropertiesTests
{
    [TestMethod]
    [Requirement("FR-PPT-137")]
    public void ComplexData_FollowsTheTableInItsOrder()
    {
        OfficeArtProperties properties = Read(out string[] codes, F.Table(0xF00B, (0x0004, 7), (0x0380, F.Text("Name")), (0x0381, F.Text("Words")), (0x0181, 9)));

        Assert.AreEqual("Name", properties.GetString(0x0380));
        Assert.AreEqual("Words", properties.GetString(0x0381));
        Assert.AreEqual(7, properties.GetInt32(0x0004, 0));
        Assert.AreEqual(9u, properties.GetUInt32(0x0181, 0));
        Assert.AreEqual(4, properties.Count);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-137")]
    public void ThreeTables_AreOneBag_AndTheLaterWins()
    {
        OfficeArtProperties properties = Read(out string[] codes, F.Table(0xF122, (0x0181, 3)), F.Table(0xF00B, (0x0181, 1), (0x0182, 5)), F.Table(0xF121, (0x0181, 2)));

        Assert.AreEqual(3, properties.GetInt32(0x0181, 0));
        Assert.AreEqual(5, properties.GetInt32(0x0182, 0));
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-138")]
    public void BooleanGroup_IsMergedBitByBitOverTheTables()
    {
        // The first table turns bit 3 off and bit 4 on; the last one, as in the files of PowerPoint, states bit 6 and then bit 4 again.
        OfficeArtProperties properties = Read(out string[] codes, F.Table(0xF00B, (0x01FF, 0x00180010)), F.Table(0xF122, (0x01FF, 0x00500040)));

        Assert.AreEqual(false, properties.GetBoolean(0x01FF, 3));
        Assert.AreEqual(false, properties.GetBoolean(0x01FF, 4));
        Assert.AreEqual(true, properties.GetBoolean(0x01FF, 6));
        Assert.IsNull(properties.GetBoolean(0x01FF, 5));
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-137")]
    public void DuplicateInOneTable_LastWinsWithPS2206()
    {
        OfficeArtProperties properties = Read(out string[] codes, F.Table(0xF00B, (0x0181, 1), (0x0181, 2)));

        Assert.AreEqual(2, properties.GetInt32(0x0181, 0));
        Assert.AreEqual("PS2206", string.Join(" ", codes));
    }

    [TestMethod]
    [Requirement("FR-PPT-138")]
    public void BooleanGroup_CountsOnlyBitsWithTheirUseBit()
    {
        // Bit 4 is used and set, bit 3 used and clear, bit 0 set but not used.
        OfficeArtProperties properties = Read(out _, F.Table(0xF00B, (0x01BF, 0x00180011)));

        Assert.AreEqual(true, properties.GetBoolean(0x01BF, 4));
        Assert.AreEqual(false, properties.GetBoolean(0x01BF, 3));
        Assert.IsNull(properties.GetBoolean(0x01BF, 0));
        Assert.IsNull(properties.GetBoolean(0x01FF, 3));
    }

    [TestMethod]
    [Requirement("FR-PPT-155")]
    public void Array_IsCheckedAgainstTheBytes()
    {
        OfficeArtProperties properties = Read(out _, F.Table(0xF00B, (0x0145, F.Array16(2, 8, F.Numbers(1, 2, 3, 4))), (0x0151, F.Array16(2, 0xFFF0, [1, 0, 2, 0, 3, 0, 0xFF, 0xFF]))));

        Assert.IsTrue(properties.TryGetArray(0x0145, 8, out OfficeArtArray wide));
        Assert.AreEqual((3, 4), wide.GetPoint(1));
        Assert.IsTrue(properties.TryGetArray(0x0151, 8, out OfficeArtArray narrow));
        Assert.AreEqual((3, -1), narrow.GetPoint(1));
    }

    [TestMethod]
    [Requirement("FR-PPT-155")]
    [DataRow(200, 8)]
    [DataRow(2, 0)]
    [DataRow(2, 4)]
    public void InconsistentArray_IsIgnoredWithPS2204(int count, int size)
    {
        var sink = new CollectingDiagnosticsSink();
        OfficeArtProperties properties = Read(sink, F.Table(0xF00B, (0x0145, F.Array16(count, size, F.Numbers(1, 2, 3, 4))), (0x0004, 7)));

        Assert.IsFalse(properties.TryGetArray(0x0145, 8, out _));
        Assert.AreEqual("PS2204", string.Join(" ", sink.Diagnostics.Select(static d => d.Code.Value)));
        Assert.AreEqual(7, properties.GetInt32(0x0004, 0));
    }

    [TestMethod]
    [Requirement("FR-PPT-155")]
    public void ArrayWhoseLengthLeavesTheHeaderOut_ShiftsNothingBehindIt()
    {
        // PowerPoint writes such arrays: the length counts the 16 bytes of the elements, and 22 bytes are there.
        byte[] table = F.Table(0xF00B, (0x0145, F.Array16(2, 8, F.Numbers(1, 2, 3, 4))), (0x0380, F.Text("Name")));
        Assert.AreEqual(22, table[10]);
        table[10] = 16;
        OfficeArtProperties properties = Read(out string[] codes, table);

        Assert.IsTrue(properties.TryGetArray(0x0145, 8, out OfficeArtArray array));
        Assert.AreEqual((3, 4), array.GetPoint(1));
        Assert.AreEqual("Name", properties.GetString(0x0380));
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-137")]
    public void LengthsBeyondTheRecord_AreClamped()
    {
        byte[] table = F.Table(0xF00B, (0x0380, F.Text("Name")));
        table[10] = 0xFF;
        table[13] = 0x7F;
        OfficeArtProperties properties = Read(out string[] codes, table);
        Assert.AreEqual("Name", properties.GetString(0x0380));
        Assert.AreEqual("PS2204", string.Join(" ", codes));

        byte[] many = F.Table(0xF00B, (0x0004, 7));
        many[1] = 0xFF;
        properties = Read(out codes, many);
        Assert.AreEqual(1, properties.Count);
        Assert.AreEqual("PS2204", string.Join(" ", codes));
    }

    [TestMethod]
    [Requirement("FR-PPT-154")]
    public void UnmappedProperties_AreKeptAsOneTable()
    {
        // 0x0193 (fillRectRight) and 0x03A9 have no place in the model.
        var fixture = F.Load(F.Shape(1, (0x03A9, new byte[] { 1, 2, 3 }), (0x0181, 0x000000FF), (0x0193, 5)));
        byte[] kept = fixture.Shapes[0].Preserved.Single(static p => p.LocalName == PreservedRecords.UnmappedPropertiesName).Data.ToArray();

        CollectionAssert.AreEqual(F.Table(0xF00B, (0x0193, 5), (0x03A9, new byte[] { 1, 2, 3 })), kept);
    }

    private static OfficeArtProperties Read(out string[] codes, params byte[][] tables)
    {
        var sink = new CollectingDiagnosticsSink();
        OfficeArtProperties properties = Read(sink, tables);
        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        return properties;
    }

    private static OfficeArtProperties Read(CollectingDiagnosticsSink sink, params byte[][] tables)
    {
        var reporter = new DiagnosticsReporter(sink);
        var reader = new RecordReader(new ReadOnlySequence<byte>(PptRecords.Container(0xF004, 0, tables)), reporter);
        foreach (RecordEntry container in reader.Root())
        {
            return OfficeArtProperties.Read(reader, container, reporter);
        }

        throw new InvalidOperationException("The container is missing.");
    }
}
