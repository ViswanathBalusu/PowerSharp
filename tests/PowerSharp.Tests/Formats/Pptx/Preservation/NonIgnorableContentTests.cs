// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of content in a namespace that is neither understood nor ignorable (T21.03.06, FR-PPTX-107): <see cref="PreservedXmlRecorder"/> keeps it like
/// any other unknown content, reports PS2110, and a load under <see cref="RepairPolicy.Strict"/> fails with it, while ignorable content, alternate
/// content, extension lists and content in understood namespaces raise nothing. The test namespaces <c>urn:test:*</c> are not understood by the
/// default set; which of them are ignorable is written in each document.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-107")]
public sealed class NonIgnorableContentTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V = "urn:test:v";
    private const string U = "urn:test:u";

    // p, a, mc, v and u declared; v ignorable, u not.
    private const string Root =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:mc=\"" + Mc + "\" xmlns:v=\"" + V + "\" xmlns:u=\"" + U + "\" mc:Ignorable=\"v\">";

    private const string PS2110 = "PS2110";

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    // Reads the document: the children of the root go through a table that knows p:cSld, whose handler keeps its unknown attributes; the rest is
    // preserved by the recorder on the node.
    private static TestNode Read(string xml, OperationScope scope, LoadReportBuilder? report = null)
    {
        var node = new TestNode("slide");
        var cSld = new TestNode("cSld");
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope, report);
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Slide], null, "cSld", 7, (_, _, _) =>
            {
                using PreservedXmlRecorder.FrameScope frame = recorder.Enter(cSld);
                _ = recorder.RecordUnknownAttributes(static (ns, local) => ns.Length == 0 && local == "name");
            }),
        ]);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "sld"))
        {
        }

        _ = table.ReadChildren(context, reader, PartKind.Slide, node, recorder.UnhandledChild);
        while (reader.Read())
        {
        }

        recorder.Complete();
        _ = node.Children.Add(cSld);
        return node;
    }

    private static (TestNode Node, int Count) ReadCounting(string xml)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        TestNode node = Read(xml, scope);
        return (node, sink.Diagnostics.Count(static d => d.Code.Value == PS2110));
    }

    private static int RepairOccurrences(string xml, out TestNode node)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var report = new LoadReportBuilder(new RepairLog(scope.Diagnostics));
        node = Read(xml, scope, report);
        LoadRepair? repair = report.Build().Repairs.SingleOrDefault(static r => r.Code.Value == PS2110);
        return repair?.Occurrences ?? 0;
    }

    // ---- reported ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownChild_InANonIgnorableNamespace_IsPreserved_WithPS2110()
    {
        const string Thing = "<u:Thing a=\"1\"><u:in/></u:Thing>";

        // The raw XML as the reader serializes it, with the declaration of u that the root made.
        const string Expected = "<u:Thing a=\"1\" xmlns:u=\"" + U + "\"><u:in /></u:Thing>";
        (TestNode node, int count) = ReadCounting(Root + "<p:cSld/>" + Thing + "</p:sld>");

        Assert.AreEqual(1, count);
        PreservedPayload payload = node.Preserved.Single();
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual(U, payload.NamespaceUri);
        Assert.AreEqual(Expected, payload.Text);
    }

    [TestMethod]
    public void NonIgnorableContent_InsideAnUnknownElementOfAnUnderstoodNamespace_IsReported()
    {
        (TestNode node, int count) = ReadCounting(Root + "<p:cSld/><p:extra><a:b><u:deep/></a:b></p:extra></p:sld>");

        Assert.AreEqual(1, count);
        Assert.HasCount(1, node.Preserved);
    }

    [TestMethod]
    public void NonIgnorableAttribute_InsideAnUnknownElement_IsReported()
    {
        (_, int count) = ReadCounting(Root + "<p:cSld/><p:extra u:flag=\"1\"/></p:sld>");

        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void UnknownAttribute_OfAKnownElement_InANonIgnorableNamespace_IsReported()
    {
        (TestNode node, int count) = ReadCounting(Root + "<p:cSld name=\"A\" u:flag=\"1\"/></p:sld>");

        Assert.AreEqual(1, count);
        PreservedPayload flag = node.Children.Single().Preserved.Single();
        Assert.AreEqual(PreservedKind.Attribute, flag.Kind);
        Assert.AreEqual(U, flag.NamespaceUri);
    }

    [TestMethod]
    public void NamespaceMadeIgnorableInsideThePayload_IsNotReported()
    {
        (TestNode node, int count) = ReadCounting(Root + "<p:cSld/><p:extra mc:Ignorable=\"u\"><u:deep/></p:extra></p:sld>");

        Assert.AreEqual(0, count);
        Assert.HasCount(1, node.Preserved);
    }

    [TestMethod]
    public void ProcessContent_OfAnIgnorableElement_IsLookedInto()
    {
        // v is ignorable, but mc:ProcessContent names v:box, so its content counts as if the wrapper were not there.
        (_, int count) = ReadCounting(Root + "<p:cSld/><p:extra mc:ProcessContent=\"v:box\"><v:box><u:deep/></v:box></p:extra></p:sld>");

        Assert.AreEqual(1, count);
    }

    // ---- not reported -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IgnorableContent_UnderstoodContent_AlternateContent_AndExtensionLists_AreNotReported()
    {
        string xml = Root
            + "<p:cSld/>"
            + "<v:gone><u:inside/></v:gone>"
            + "<p:extra v:flag=\"1\"><a:b/></p:extra>"
            + "<p:more><mc:AlternateContent><mc:Choice Requires=\"u\"><u:x/></mc:Choice><mc:Fallback><p:y/></mc:Fallback></mc:AlternateContent></p:more>"
            + "<p:withExt><p:extLst><p:ext uri=\"{1}\"><u:data/></p:ext></p:extLst></p:withExt>"
            + "</p:sld>";

        (TestNode node, int count) = ReadCounting(xml);

        Assert.AreEqual(0, count);
        Assert.HasCount(4, node.Preserved);
    }

    [TestMethod]
    public void WithoutALoadReport_PS2110_IsReportedOncePerRecorder()
    {
        (TestNode node, int count) = ReadCounting(Root + "<p:cSld u:flag=\"1\"/><u:one/><u:two/></p:sld>");

        Assert.AreEqual(1, count);
        Assert.HasCount(2, node.Preserved);
    }

    // ---- repair policy -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WithALoadReport_EveryOccurrenceCounts_AndTheDiagnosticIsRaisedOnce()
    {
        int occurrences = RepairOccurrences(Root + "<p:cSld u:flag=\"1\"/><u:one/><u:two/></p:sld>", out TestNode node);

        Assert.AreEqual(3, occurrences);
        Assert.HasCount(2, node.Preserved);
        Assert.HasCount(1, node.Children.Single().Preserved);
    }

    [TestMethod]
    public void WithALoadReport_IgnorableContent_IsNoRepair()
    {
        Assert.AreEqual(0, RepairOccurrences(Root + "<p:cSld v:flag=\"1\"/><v:one/><p:extra/></p:sld>", out _));
    }

    [TestMethod]
    public void UnderTheStrictPolicy_NonIgnorableUnknownContent_FailsTheLoad()
    {
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict });
        CorruptDocumentException thrown = Assert.Throws<CorruptDocumentException>(() => sink.Run(() =>
        {
            using var scope = new OperationScope(ResourceLimits.Server, sink.Reporter);
            var report = new LoadReportBuilder(new RepairLog(sink.Reporter));
            _ = Read(Root + "<p:cSld/><u:thing/></p:sld>", scope, report);
            return 0;
        }));

        Assert.AreEqual(PS2110, thrown.Code.Value);
    }

    [TestMethod]
    public void UnderTheStrictPolicy_IgnorableUnknownContent_Loads()
    {
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Strict });
        int preserved = sink.Run(() =>
        {
            using var scope = new OperationScope(ResourceLimits.Server, sink.Reporter);
            var report = new LoadReportBuilder(new RepairLog(sink.Reporter));
            return Read(Root + "<p:cSld/><v:thing/></p:sld>", scope, report).Preserved.Count;
        });

        Assert.AreEqual(1, preserved);
    }

    [TestMethod]
    public void UnderTheLenientPolicy_TheLoadSucceeds_WithTheRepairInTheReport()
    {
        var sink = RepairingDiagnosticsSink.Create(new LoadOptions { Repair = RepairPolicy.Repair });
        LoadReport built = sink.Run(() =>
        {
            using var scope = new OperationScope(ResourceLimits.Server, sink.Reporter);
            var report = new LoadReportBuilder(new RepairLog(sink.Reporter));
            _ = Read(Root + "<p:cSld/><u:thing/></p:sld>", scope, report);
            return report.Build();
        });

        LoadRepair repair = built.Repairs.Single(static r => r.Code.Value == PS2110);
        Assert.AreEqual(PartName, repair.PartName);
        Assert.IsTrue(repair.StrictFails);
    }
}
