// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The client data of a shape (T22.08.04). The type numbers are the ones of [MS-PPT] 2.13.24.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ClientDataDispatcherTests
{
    [TestMethod]
    [Requirement("FR-PPT-149")]
    public void EachChild_GoesToItsHandler()
    {
        byte[] data = F.ClientData(
            PptRecords.Atom(0x0BDB, [0x05]),
            PptRecords.Atom(0x0BDC, [0x04]),
            PptRecords.Atom(0x0BC1, PptRecords.U32(17)),
            PptRecords.Container(0x1014, 0),
            PptRecords.Container(0x0FF2, 0),
            PptRecords.Container(0x0FF2, 1),
            PptRecords.Atom(0x0BC3, [0xFF, 0xFF, 0xFF, 0xFF, 13, 2, 0, 0]),
            PptRecords.Atom(0x0FE7, new byte[12]),
            PptRecords.Atom(0x0BDD, [3]),
            PptRecords.Atom(0x041F, PptRecords.U32(4)),
            PptRecords.Atom(0x0420, [1]),
            PptRecords.Atom(0x0426, new byte[8]),
            PptRecords.Container(0x1388, 0),
            PptRecords.Atom(0x7777, [1, 2]));
        var reader = new RecordReader(new ReadOnlySequence<byte>(data), new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var fake = new Recorder();
        foreach (RecordEntry record in reader.Root())
        {
            ClientDataDispatcher.Dispatch(reader, record, fake);
            break;
        }

        string[] expected =
        [
            "flags 5 False", "flags 4 True", "object 17", "animation 1014", "interactive False", "interactive True", "placeholder -1 13 2", "recolor FE7",
            "round trip BDD", "round trip 41F", "round trip 420", "round trip 426", "tags 1388", "unknown 7777",
        ];
        CollectionAssert.AreEqual(expected, fake.Calls);
    }

    [TestMethod]
    [Requirement("FR-PPT-149")]
    public void UnknownChild_IsPreservedOnTheShape()
    {
        byte[] unknown = PptRecords.Atom(0x7777, [1, 2]);
        var fixture = F.Load(F.ShapeRecord(1, 2049, F.HaveTypeFlag, [], F.ClientData(unknown)));

        CollectionAssert.AreEqual(unknown, fixture.Shapes[0].Preserved.Single().Data.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PPT-153")]
    public void MasterShape_IsGivenToTheSink_WhenTheFlagIsSet()
    {
        var fixture = F.Load(
            F.ShapeRecord(1, 2049, F.HaveTypeFlag | F.HaveMasterFlag, [(0x0301, 4242)], F.Placeholder(0, 13)),
            F.ShapeRecord(1, 2050, F.HaveTypeFlag, [(0x0301, 4242)]));

        Assert.AreEqual(4242u, fixture.Contexts[0].MasterShapeId);
        Assert.AreEqual((byte)13, fixture.Contexts[0].Placeholder!.Value.PlacementId);
        Assert.IsNull(fixture.Contexts[1].MasterShapeId);
        Assert.IsNull(fixture.Contexts[1].Placeholder);
    }

    [TestMethod]
    [Requirement("FR-PPT-149")]
    public void ShortAtom_IsReportedAndSkipped()
    {
        var fixture = F.Load(F.ShapeRecord(1, 2049, F.HaveTypeFlag, [], F.ClientData(PptRecords.Atom(0x0BC3, [1, 2]))));

        Assert.IsNull(fixture.Contexts[0].Placeholder);
        Assert.AreEqual("PS2204", string.Join(" ", fixture.Codes));
    }

    private sealed class Recorder : IPptClientDataHandler
    {
        public List<string> Calls { get; } = [];

        public void OnPlaceholder(PptPlaceholderAtom placeholder)
        {
            Add($"placeholder {placeholder.Position} {placeholder.PlacementId} {placeholder.Size}");
        }

        public void OnRecolor(in RecordEntry record)
        {
            Add($"recolor {record.Header.Type:X}");
        }

        public void OnExternalObject(uint externalObjectId)
        {
            Add($"object {externalObjectId}");
        }

        public void OnAnimation(in RecordEntry record)
        {
            Add($"animation {record.Header.Type:X}");
        }

        public void OnInteractive(in RecordEntry record, bool isHover)
        {
            Add($"interactive {isHover}");
        }

        public void OnFlags(byte flags, bool isVersion10)
        {
            Add($"flags {flags} {isVersion10}");
        }

        public void OnRoundTrip(in RecordEntry record)
        {
            Add($"round trip {record.Header.Type:X}");
        }

        public void OnTags(in RecordEntry record)
        {
            Add($"tags {record.Header.Type:X}");
        }

        public void OnUnknown(in RecordEntry record)
        {
            Add($"unknown {record.Header.Type:X}");
        }

        private void Add(FormattableString text)
        {
            Calls.Add(text.ToString(CultureInfo.InvariantCulture));
        }
    }
}
