// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of the alternate-content strategy of spec 21 section 6.3 (T21.03.04): <see cref="AlternateContentPreserver"/> records each
/// <c>mc:AlternateContent</c> block with what its selected branch produced and the canonical content hash, and <see cref="AlternateContentSave"/> writes an
/// unchanged block byte for byte, hands a changed one to its owner's writer or regenerates it with PS2112, and drops a deleted one; PS2111 reports a block
/// without a selected branch. The documents are written by hand: the expected outputs are the literal block texts or the structures that the steps of
/// section 6.3 describe, and the expected hashes are computed here with the framing that the strategy documents.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-026")]
[Requirement("FR-PPTX-106")]
[Requirement("SR-PPTX-041")]
public sealed class AlternateContentTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Am3d = "http://schemas.microsoft.com/office/drawing/2017/model3d";
    private const string Zz = "urn:test:zz";

    // p, mc, a16 (understood) and zz (neither understood nor ignorable; only Requires names it) declared.
    private const string Root =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\" xmlns:zz=\"" + Zz + "\">";

    private const string End = "</p:sld>";

    // A transition with an a16 choice, which is selected, and a fallback.
    private const string ChoiceBlock =
        "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:transition spd=\"fast\"/></mc:Choice><mc:Fallback><p:transition/></mc:Fallback></mc:AlternateContent>";

    // A transition whose only choice requires zz, which is not understood: the fallback is selected.
    private const string FallbackBlock =
        "<mc:AlternateContent><mc:Choice Requires=\"zz\"><p:transition spd=\"fast\"/></mc:Choice><mc:Fallback><p:transition/></mc:Fallback></mc:AlternateContent>";

    private const string PS2111 = "PS2111";
    private const string PS2112 = "PS2112";
    private const string PS0654 = "PS0654";
    private const string One = "urn:test:one";

    private static readonly string[] s_a16 = [A16];
    private static readonly string[] s_zz = [Zz];
    private static readonly string[] s_one = [One];
    private static readonly int[] s_owners = [15, 15, 20, 20];
    private static readonly bool[] s_boundOnce = [true];
    private static readonly bool[] s_boundThenNot = [true, false];

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    // The canonical writer of the test nodes: the element named after the node, in PresentationML, with its value.
    private static void Canonical(XmlWriter writer, ModelNode node)
    {
        var test = (TestNode)node;
        writer.WriteStartElement("p", test.Name, P);
        writer.WriteAttributeString("v", test.Value.ToString(CultureInfo.InvariantCulture));
        writer.WriteEndElement();
    }

    private sealed class Part
    {
        public required TestNode Slide { get; init; }

        public required AlternateContentLayout Layout { get; init; }

        public required CollectingDiagnosticsSink Sink { get; init; }

        public required OperationScope Scope { get; init; }

        public List<bool> Bound { get; } = [];

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }
    }

    // Reads a slide part. The table knows p:transition, whose handler makes a node, binds it and puts it in the slide's slot, and p:timing, whose
    // handler makes a node and binds it; every other child of the root is preserved by the recorder.
    private static Part Read(string xml, LoadReportBuilder? report = null, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var slide = new TestNode("slide");
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, slide, scope, report);
        var preserver = new AlternateContentPreserver(recorder, reader, report);
        var bound = new List<bool>();
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Slide], null, "transition", 20, (c, r, owner) =>
            {
                var node = new TestNode(r.LocalName);
                bound.Add(preserver.Bind(node));
                _ = ((TestNode)owner).SetSlot(node);
            }),
            new PptxElementHandlerRow([PartKind.Slide], null, "timing", 20, (c, r, owner) =>
            {
                var node = new TestNode(r.LocalName);
                bound.Add(preserver.Bind(node));
                _ = ((TestNode)owner).AdoptChild(node);
            }),
        ]);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "sld"))
        {
        }

        _ = table.ReadChildren(context, reader, PartKind.Slide, slide, preserver.UnhandledChild);
        while (reader.Read())
        {
        }

        AlternateContentLayout layout = preserver.Complete(Canonical);
        var part = new Part { Slide = slide, Layout = layout, Sink = sink, Scope = scope };
        part.Bound.AddRange(bound);
        return part;
    }

    // Writes the slide as a part writer does: the payloads through the save's plan, the root through the emitter, gap 0, the slot node unless a block
    // writes it, gap 1.
    private static string Write(Part part, AlternateContentSave save)
    {
        var emitter = new PreservedXmlEmitter(part.Scope, null, PartName);
        var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, part.Scope, PartName))
        {
            _ = save.Plan(emitter, part.Slide);
            emitter.StartRoot(writer, "sld", new NamespaceOrder("p", P));
            _ = save.WriteGap(writer.Writer, emitter, part.Slide, 0, Canonical);
            if (part.Slide.Slot is { } child && !save.IsCovered(child))
            {
                Canonical(writer.Writer, child);
            }

            _ = save.WriteGap(writer.Writer, emitter, part.Slide, 1, Canonical);
            writer.EndElement();
            writer.Complete();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF');
    }

    private static AlternateContentSave Save(Part part, PptxAlternateContentTable? table = null)
    {
        return part.Layout.PrepareSave(Canonical, part.Scope, PartName, table);
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static XElement Root0(string xml)
    {
        return XDocument.Parse(xml).Root!;
    }

    // SHA-256 over the framed items: 'N', the little-endian length, then the UTF-8 of the node's canonical serialization; the same for payloads with 'P'.
    private static byte[] ExpectedHash(params (char Mark, string Text)[] items)
    {
        var bytes = new List<byte>();
        foreach ((char mark, string text) in items)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            byte[] length = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
            bytes.Add((byte)mark);
            bytes.AddRange(length);
            bytes.AddRange(data);
        }

        return SHA256.HashData(bytes.ToArray());
    }

    // ---- step 3: recording ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_RecordsTheBlock_TheSelectedBranch_TheNodeItProduced_AndItsHash()
    {
        Part part = Read(Root + ChoiceBlock + End);

        AlternateContentBlock block = part.Layout.Blocks.Single();
        Assert.AreEqual(0, block.SelectedChoice);
        Assert.IsTrue(block.IsResolved);
        Assert.AreEqual(1, block.Level);
        Assert.AreSame(part.Slide, block.Container);
        Assert.AreEqual(PreservedKind.AlternateContent, block.Payload.Kind);
        Assert.IsTrue(part.Slide.Preserved.Contains(block.Payload));
        Assert.AreEqual(1, block.ChoiceCount);
        Assert.AreEqual(1, block.FallbackCount);
        CollectionAssert.AreEqual(s_a16, block.RequiredNamespaces.ToArray());
        Assert.AreEqual(P, block.ContentNamespace);
        Assert.AreEqual("transition", block.ContentLocalName);
        Assert.AreSame(part.Slide.Slot, block.Nodes.Single());
        CollectionAssert.AreEqual(s_boundOnce, part.Bound);

        // The canonical serialization of the node: <p:transition v="0" /> with the declaration of p, framed and hashed.
        byte[] expected = ExpectedHash(('N', "<p:transition v=\"0\" xmlns:p=\"" + P + "\" />"));
        CollectionAssert.AreEqual(expected, block.Hash.ToArray());
    }

    [TestMethod]
    public void Read_AnElementAfterTheBlock_IsNotBoundToIt()
    {
        Part part = Read(Root + ChoiceBlock + "<p:timing/>" + End);

        CollectionAssert.AreEqual(s_boundThenNot, part.Bound);
        Assert.AreEqual(1, part.Layout.Blocks.Single().Items.Length);
    }

    [TestMethod]
    public void Read_FallbackSelected_WhenTheChoiceRequiresANamespaceThatIsNotUnderstood()
    {
        Part part = Read(Root + FallbackBlock + End);

        AlternateContentBlock block = part.Layout.Blocks.Single();
        Assert.AreEqual(PreservedMceContext.FallbackChoice, block.SelectedChoice);
        CollectionAssert.AreEqual(s_zz, block.RequiredNamespaces.ToArray());
        Assert.AreEqual(1, block.StaleBranchCount);
        Assert.AreSame(part.Slide.Slot, block.Nodes.Single());
    }

    [TestMethod]
    public void Read_BlockWithoutAnUnderstoodChoiceOrFallback_IsPreserved_WithPS2111_AndNoModelContent()
    {
        const string Block = "<mc:AlternateContent><mc:Choice Requires=\"zz\"><p:transition/></mc:Choice></mc:AlternateContent>";
        Part part = Read(Root + Block + Block + End);

        Assert.AreEqual(1, part.Count(PS2111));
        Assert.IsNull(part.Slide.Slot);
        Assert.AreEqual(2, part.Layout.Blocks.Length);
        foreach (AlternateContentBlock block in part.Layout.Blocks)
        {
            Assert.IsFalse(block.IsResolved);
            Assert.AreEqual(PreservedMceContext.NoChoice, block.SelectedChoice);
            Assert.IsTrue(block.Items.IsEmpty);
        }

        AlternateContentSave save = Save(part);
        Assert.AreEqual(AlternateContentAction.WriteRecorded, save.GetAction(part.Layout.Blocks[0]));
        string written = Write(part, save);
        Assert.AreEqual(2, Occurrences(written, part.Layout.Blocks[0].Payload.Text!));
    }

    [TestMethod]
    public void Read_PS2111_GoesThroughTheRepairLog_AndDoesNotFailUnderStrict()
    {
        const string Block = "<mc:AlternateContent><mc:Choice Requires=\"zz\"><p:transition/></mc:Choice></mc:AlternateContent>";
        var log = new RepairLog(new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var report = new LoadReportBuilder(log);
        _ = Read(Root + Block + Block + End, report);

        LoadRepair repair = report.Build().Repairs.Single(static r => r.Code.Value == PS2111);
        Assert.AreEqual(2, repair.Occurrences);
        Assert.AreEqual(PartName, repair.PartName);
        Assert.IsFalse(repair.StrictFails);
    }

    // ---- step 4: unchanged ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Unchanged_BlockIsWrittenByteForByte_AndItsNodeOnlyOnce()
    {
        Part part = Read(Root + ChoiceBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.WriteRecorded, save.GetAction(block));
        Assert.IsTrue(save.IsCovered(part.Slide.Slot!));
        Assert.AreEqual(1, Occurrences(written, block.Payload.Text!));
        Assert.AreEqual(1, Occurrences(written, "<mc:AlternateContent"));
        Assert.AreEqual(2, Occurrences(written, "<p:transition"));
        Assert.AreEqual(0, part.Count(PS2112));
    }

    [TestMethod]
    public void Unchanged_FallbackOnlyBlock_IsWrittenAsRecorded()
    {
        const string Block = "<mc:AlternateContent><mc:Fallback><p:transition/></mc:Fallback></mc:AlternateContent>";
        Part part = Read(Root + Block + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(PreservedMceContext.FallbackChoice, block.SelectedChoice);
        Assert.AreEqual(0, block.ChoiceCount);
        Assert.AreEqual(AlternateContentAction.WriteRecorded, save.GetAction(block));
        Assert.AreEqual(1, Occurrences(written, block.Payload.Text!));
        Assert.AreEqual(1, Occurrences(written, "<p:transition"));
    }

    [TestMethod]
    public void Unchanged_UnknownChildOfTheSelectedBranch_IsWrittenOnce()
    {
        // p:foo has no handler: the recorder keeps it as a payload, and the block's text holds it as well (spec 21 open question 11).
        const string Block = "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:foo x=\"1\"/></mc:Choice><mc:Fallback/></mc:AlternateContent>";
        Part part = Read(Root + Block + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        PreservedPayload foo = part.Slide.Preserved.Single(static p => p.Kind == PreservedKind.Element);

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreSame(foo, block.Items.Single().Payload);
        Assert.IsTrue(save.IsCovered(foo));
        Assert.AreEqual(AlternateContentAction.WriteRecorded, save.GetAction(block));
        Assert.AreEqual(1, Occurrences(written, "<p:foo"));
        Assert.AreEqual(1, Occurrences(written, block.Payload.Text!));
    }

    // ---- step 5: owner writer -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Changed_WithAnOwnerWriter_TheOwnerWritesTheConstruct()
    {
        Part part = Read(Root + ChoiceBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        part.Slide.Slot!.Value = 5;
        AlternateContentRecord? seenRecord = null;
        IReadOnlyList<ModelNode>? seenNodes = null;
        var table = new PptxAlternateContentTable(
        [
            new PptxAlternateContentRow("transition", null, P, "transition", "test", 20, (writer, _, record, nodes) =>
            {
                seenRecord = record;
                seenNodes = nodes;
                writer.WriteStartElement("p", "owned", P);
                writer.WriteEndElement();
            }),
        ]);

        AlternateContentSave save = Save(part, table);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.WriteOwner, save.GetAction(block));
        Assert.AreSame(block.Record, seenRecord);
        Assert.AreSame(part.Slide.Slot, seenNodes!.Single());
        XElement root = Root0(written);
        Assert.AreEqual(XName.Get("owned", P), root.Elements().Single().Name);
        Assert.AreEqual(0, part.Count(PS2112));
    }

    // ---- step 6: regenerated --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Changed_WithoutAnOwnerWriter_OneChoiceWithTheOriginalRequires_AndTheFallbackDropped_PS2112()
    {
        Part part = Read(Root + ChoiceBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        part.Slide.Slot!.Value = 5;

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.Regenerate, save.GetAction(block));
        XElement alternate = Root0(written).Elements().Single();
        Assert.AreEqual(XName.Get("AlternateContent", Mc), alternate.Name);
        XElement choice = alternate.Elements().Single();
        Assert.AreEqual(XName.Get("Choice", Mc), choice.Name);
        Assert.AreEqual("a16", (string?)choice.Attribute("Requires"));
        XElement transition = choice.Elements().Single();
        Assert.AreEqual(XName.Get("transition", P), transition.Name);
        Assert.AreEqual("5", (string?)transition.Attribute("v"));
        Assert.AreEqual(1, part.Count(PS2112));
        Assert.AreEqual(1, part.Count(PS0654));
    }

    [TestMethod]
    public void Changed_FromTheFallback_TheContentIsWrittenWithoutABlock_PS2112()
    {
        Part part = Read(Root + FallbackBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        part.Slide.Slot!.Value = 7;

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.Regenerate, save.GetAction(block));
        XElement transition = Root0(written).Elements().Single();
        Assert.AreEqual(XName.Get("transition", P), transition.Name);
        Assert.AreEqual("7", (string?)transition.Attribute("v"));
        Assert.AreEqual(0, Occurrences(written, "AlternateContent"));
        Assert.AreEqual(1, part.Count(PS2112));
    }

    [TestMethod]
    public void Changed_BlockWithoutStaleBranches_IsRegeneratedWithoutPS2112()
    {
        const string Block = "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:transition/></mc:Choice></mc:AlternateContent>";
        Part part = Read(Root + Block + End);
        part.Slide.Slot!.Value = 1;

        string written = Write(part, Save(part));

        Assert.AreEqual(1, Occurrences(written, "<mc:Choice"));
        Assert.AreEqual(0, part.Count(PS2112));
    }

    // ---- step 7: deleted -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Deleted_TheBlockIsDropped()
    {
        Part part = Read(Root + ChoiceBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        _ = part.Slide.SetSlot(null);

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.Drop, save.GetAction(block));
        Assert.IsTrue(Root0(written).IsEmpty);
        Assert.AreEqual(0, part.Count(PS2112));
    }

    [TestMethod]
    public void Deleted_UnknownBranchChild_DropsTheBlock()
    {
        const string Block = "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:foo/></mc:Choice></mc:AlternateContent>";
        Part part = Read(Root + Block + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        Assert.IsTrue(part.Slide.Preserved.Remove(block.Items.Single().Payload!));

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.Drop, save.GetAction(block));
        Assert.IsTrue(Root0(written).IsEmpty);
    }

    [TestMethod]
    public void Detached_BlockPayloadTakenOff_TheNodeIsWrittenOnItsOwn()
    {
        Part part = Read(Root + ChoiceBlock + End);
        AlternateContentBlock block = part.Layout.Blocks.Single();
        Assert.IsTrue(part.Slide.Preserved.Remove(block.Payload));

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.AreEqual(AlternateContentAction.Detached, save.GetAction(block));
        Assert.IsFalse(save.IsCovered(part.Slide.Slot!));
        Assert.AreEqual(XName.Get("transition", P), Root0(written).Elements().Single().Name);
    }

    // ---- nesting ----------------------------------------------------------------------------------------------------------------------------------

    private static string Nested(int depth, string content)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            builder.Append("<mc:AlternateContent><mc:Choice Requires=\"a16\">");
        }

        builder.Append(content);
        for (int i = 0; i < depth; i++)
        {
            builder.Append("</mc:Choice></mc:AlternateContent>");
        }

        return builder.ToString();
    }

    [TestMethod]
    public void Nested_UpToMaxAlternateContentDepth_EachBlockHoldsTheNextOne_AndTheUnchangedOutermostIsWrittenOnce()
    {
        int depth = ResourceLimits.Server.MaxAlternateContentDepth;
        Part part = Read(Root + Nested(depth, "<p:transition/>") + End);

        Assert.AreEqual(depth, part.Layout.Blocks.Length);
        for (int i = 0; i < depth; i++)
        {
            AlternateContentBlock block = part.Layout.Blocks[i];
            Assert.AreEqual(i + 1, block.Level);
            AlternateContentItem item = block.Items.Single();
            if (i < depth - 1)
            {
                Assert.AreSame(part.Layout.Blocks[i + 1], item.Block);
            }
            else
            {
                Assert.AreSame(part.Slide.Slot, item.Node);
            }
        }

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.IsTrue(part.Layout.Blocks.All(b => save.GetAction(b) == AlternateContentAction.WriteRecorded));
        Assert.AreEqual(1, Occurrences(written, part.Layout.Blocks[0].Payload.Text!));
        Assert.AreEqual(depth, Occurrences(written, "<mc:AlternateContent"));
        Assert.AreEqual(1, Occurrences(written, "<p:transition"));
    }

    [TestMethod]
    public void Nested_Changed_EveryLevelIsRegenerated_AroundTheNewContent()
    {
        int depth = ResourceLimits.Server.MaxAlternateContentDepth;
        Part part = Read(Root + Nested(depth, "<p:transition/>") + End);
        part.Slide.Slot!.Value = 3;

        AlternateContentSave save = Save(part);
        string written = Write(part, save);

        Assert.IsTrue(part.Layout.Blocks.All(b => save.GetAction(b) == AlternateContentAction.Regenerate));
        XElement current = Root0(written);
        for (int i = 0; i < depth; i++)
        {
            XElement alternate = current.Elements().Single();
            Assert.AreEqual(XName.Get("AlternateContent", Mc), alternate.Name);
            current = alternate.Elements().Single();
            Assert.AreEqual(XName.Get("Choice", Mc), current.Name);
        }

        Assert.AreEqual("3", (string?)current.Elements().Single().Attribute("v"));
        Assert.AreEqual(0, part.Count(PS2112));
    }

    [TestMethod]
    public void Nested_BeyondMaxAlternateContentDepth_FailsWithPS0511()
    {
        int depth = ResourceLimits.Server.MaxAlternateContentDepth + 1;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(Root + Nested(depth, "<p:transition/>") + End));

        Assert.AreEqual(LimitIds.MaxAlternateContentDepth, exception.LimitId);
    }

    // ---- the writer table -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WriterTable_ShipsPlaceholderRowsForTheConstructsOfChapters15And20()
    {
        ImmutableArray<PptxAlternateContentRow> rows = PptxAlternateContentWriters.Default.Rows;

        CollectionAssert.AreEqual(s_owners, rows.Select(static r => r.Owner).ToArray());
        Assert.IsTrue(rows.All(static r => !r.IsRegistered));
    }

    [TestMethod]
    public void WriterTable_FindsTheRowOfTheConstruct_ByRequiredNamespaceOrContentElement()
    {
        const string Model =
            "<mc:AlternateContent xmlns:am3d=\"" + Am3d + "\"><mc:Choice Requires=\"am3d\"><p:graphicFrame/></mc:Choice><mc:Fallback><p:pic/></mc:Fallback></mc:AlternateContent>";
        Part part = Read(Root + Model + ChoiceBlock + End);

        Assert.IsTrue(PptxAlternateContentWriters.Default.TryGet(part.Layout.Blocks[0], out PptxAlternateContentRow? model));
        Assert.AreEqual("3D model", model!.Construct);
        Assert.IsTrue(PptxAlternateContentWriters.Default.TryGet(part.Layout.Blocks[1], out PptxAlternateContentRow? transition));
        Assert.AreEqual("Slide transition", transition!.Construct);
    }

    [TestMethod]
    public void WriterRow_WithoutACondition_IsRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PptxAlternateContentRow("x", null, null, null, "c", 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PptxAlternateContentRow("x", null, P, null, "c", 1));
    }

    // ---- the understood-namespace set -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnderstoodSet_HoldsTheChapter06SetForTheMilestone_AndNotLaterNamespaces()
    {
        UnderstoodNamespaces set = PptxUnderstoodNamespaces.Default;

        Assert.IsTrue(set.IsUnderstood(P));
        Assert.IsTrue(set.IsUnderstood(A));
        Assert.IsTrue(set.IsUnderstood(A16));
        Assert.IsTrue(set.IsUnderstood("http://schemas.microsoft.com/office/powerpoint/2018/8/main"));
        Assert.IsTrue(set.IsUnderstood("http://schemas.microsoft.com/office/thememl/2012/main"));
        Assert.IsTrue(set.IsUnderstood("http://schemas.microsoft.com/office/powerpoint/2010/main"), "The ink mapping reads p14.");
        Assert.IsTrue(set.IsUnderstood("http://schemas.microsoft.com/office/drawing/2010/main"), "The math reader reads a14:m.");
        Assert.IsTrue(set.IsUnderstood(Am3d), "The 3D model mapping reads am3d.");
    }

    [TestMethod]
    public void UnderstoodSet_IsTheDefaultOfThePptxReadContext()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.AreSame(PptxUnderstoodNamespaces.MceOptions, new PptxReadContext(scope).Mce);
        Assert.AreSame(PptxUnderstoodNamespaces.Default, PptxUnderstoodNamespaces.MceOptions.Understood);
    }

    private static void ReadNothing(PptxReadContext context, PptxPartReader reader, object owner)
    {
    }

    private static void WriteNothing(PptxXmlWriter writer, object owner)
    {
    }

    [TestMethod]
    public void UnderstoodSet_AddsAnExtensionNamespace_OnlyWhenEveryRowNamingItIsRegistered()
    {
        const string Two = "urn:test:two";
        const string Three = "urn:test:three";
        ImmutableArray<PptxExtensionParent> parents = [new(P, "sld")];
        var extensions = new PptxExtensionTable(
        [
            new PptxExtensionRow(parents, "{00000000-0000-0000-0000-000000000001}", "one:a", One, PptxExtensionStatus.Confirmed, "c", [7], ReadNothing, WriteNothing),
            new PptxExtensionRow(parents, "{00000000-0000-0000-0000-000000000002}", "two:a", Two, PptxExtensionStatus.Confirmed, "c", [7], ReadNothing, WriteNothing),
            new PptxExtensionRow(parents, "{00000000-0000-0000-0000-000000000003}", "one:b", One, PptxExtensionStatus.Confirmed, "c", [7], ReadNothing, WriteNothing),
            new PptxExtensionRow(parents, "{00000000-0000-0000-0000-000000000004}", "two:b", Two, PptxExtensionStatus.Confirmed, "c", [7]),
            new PptxExtensionRow(parents, "{00000000-0000-0000-0000-000000000005}", "three:a", Three, PptxExtensionStatus.Confirmed, "c", [7], ReadNothing),
        ]);

        CollectionAssert.AreEqual(s_one, PptxUnderstoodNamespaces.GetModelledExtensionNamespaces(extensions).ToArray());
        UnderstoodNamespaces set = PptxUnderstoodNamespaces.Generate(UnderstoodNamespaces.Default, new PptxElementHandlerTable([]), extensions);
        Assert.IsTrue(set.IsUnderstood(One));
        Assert.IsFalse(set.IsUnderstood(Two));
        Assert.IsFalse(set.IsUnderstood(Three));
        Assert.IsTrue(set.IsUnderstood(A16));
    }

    [TestMethod]
    public void UnderstoodSet_HandOffTableAddsPresentationMl_AndNothingAddedGivesTheBaseline()
    {
        UnderstoodNamespaces empty = UnderstoodNamespaces.Default.Without(P);
        var handlers = new PptxElementHandlerTable([new PptxElementHandlerRow([PartKind.Slide], null, "cSld", 7)]);
        var noExtensions = new PptxExtensionTable([]);

        Assert.IsTrue(PptxUnderstoodNamespaces.Generate(empty, handlers, noExtensions).IsUnderstood(P));
        Assert.AreSame(empty, PptxUnderstoodNamespaces.Generate(empty, new PptxElementHandlerTable([]), noExtensions));

        // The shipped extension table registers the p188:commentRel row (T07.16.06) and so adds the namespace of that row to the set; the other rows are placeholders.
        Assert.IsTrue(PptxUnderstoodNamespaces.GetModelledExtensionNamespaces(PptxExtensions.Default).Contains("http://schemas.microsoft.com/office/powerpoint/2018/8/main"));
    }
}
