// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Tags;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.16.01: the structure tree and the parent tree.</summary>
[TestClass]
public sealed class PdfStructureBuilderTests
{
    [TestMethod]
    [Requirement("FR-PDF-330")]
    [Requirement("FR-PDF-331")]
    [Requirement("FR-PDF-333")]
    public void Tree_HasOneDocumentWithTheTagsOfThePagesInOrder()
    {
        byte[] file = TaggedPdf.Export(
            TaggedPdf.Settings,
            page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
            {
                TaggedPdf.Tag(page, StructureRole.H1, () => TaggedPdf.Rect(page, 10));
                TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 20));
            }),
            page => TaggedPdf.Tag(page, StructureRole.Document, () => TaggedPdf.Tag(page, StructureRole.Figure, () => TaggedPdf.Rect(page, 30))));

        Assert.AreEqual("Document(Sect(H1[0] P[1]) Figure[0])", TaggedPdf.Tree(file));
        Assert.AreEqual("0:H1,P 1:Figure", TaggedPdf.ParentTree(file));

        string text = ExportedPdf.Latin1(file);
        Assert.Contains("/ParentTreeNextKey 2", text);
        Assert.Contains("/MarkInfo<</Marked true>>", text);
        Assert.Contains("/StructParents 0", text);
        Assert.Contains("/StructParents 1", text);
        Assert.DoesNotContain("/NS", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-333")]
    public void Content_AroundAChildElementGetsAnMcidOfItsOwn()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.P, () =>
        {
            TaggedPdf.Rect(page, 10);
            TaggedPdf.Rect(page, 20);
            TaggedPdf.Tag(page, StructureRole.Span, () => TaggedPdf.Rect(page, 30));
            TaggedPdf.Rect(page, 40);
        }));
        Assert.Contains("/K[0 ", TaggedPdf.Elements(file, "P")[0]);
        Assert.AreEqual("Document(P[0 2](Span[1]))", TaggedPdf.Tree(file));
        Assert.AreEqual("0:P,Span,P", TaggedPdf.ParentTree(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-332")]
    public void Siblings_StayInTheOrderOfTheTagsUnlessTheyHaveAnIndex()
    {
        static string Tree(int? first, int? second)
        {
            return TaggedPdf.Tree(TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
            {
                TaggedPdf.Tag(page, new StructureTag(StructureRole.P, readingOrder: first), () => TaggedPdf.Rect(page, 50));
                TaggedPdf.Tag(page, new StructureTag(StructureRole.H1, readingOrder: second), () => TaggedPdf.Rect(page, 10));
            })));
        }

        Assert.AreEqual("Document(Sect(P[0] H1[1]))", Tree(null, null));
        Assert.AreEqual("Document(Sect(H1[1] P[0]))", Tree(2, 1));
    }

    [TestMethod]
    public void EmptyElements_AreLeftOutUnlessTheirPresenceSaysSomething()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
        {
            TaggedPdf.Tag(page, StructureRole.P, static () => { });
            TaggedPdf.Tag(page, new StructureTag(StructureRole.Figure, alternateText: "A picture"), static () => { });
            TaggedPdf.Tag(page, StructureRole.Table, () => TaggedPdf.Tag(page, StructureRole.TR, () => TaggedPdf.Tag(page, StructureRole.TD, static () => { })));
        }));
        Assert.AreEqual("Document(Sect(Figure[0] Table(TR(TD))))", TaggedPdf.Tree(file));
        Assert.Contains("/Figure <</MCID 0>> BDC\nEMC\n", ExportedPdf.ContentStreams(file)[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-333")]
    public void TagsInAGroup_BelongToTheContentOfTheForm()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Sect, () =>
        {
            TaggedPdf.Tag(page, StructureRole.H1, () => TaggedPdf.Rect(page, 10));
            page.PushLayer(new LayerParams(0.5f));
            TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 20));
            TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 30));
            page.PopLayer();
        }));

        (int number, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(static stream => stream.Dictionary.Contains("/Transparency", StringComparison.Ordinal));
        string form = number.ToString(CultureInfo.InvariantCulture);
        Assert.AreEqual("Document(Sect(H1[0] P[{MCRStm " + form + " 0 RMCID 0}] P[{MCRStm " + form + " 0 RMCID 1}]))", TaggedPdf.Tree(file));
        Assert.AreEqual("0:H1 1:P,P", TaggedPdf.ParentTree(file));
        Assert.Contains("/StructParents 1", dictionary);
        Assert.Contains("/P <</MCID 1>> BDC", ExportedPdf.Latin1(data));

        // The form itself is not content of an element.
        string content = ExportedPdf.ContentStreams(file)[0];
        Assert.IsLessThan(content.IndexOf(" Do", StringComparison.Ordinal), content.LastIndexOf("EMC", StringComparison.Ordinal));
    }

    [TestMethod]
    public void GroupWithoutTags_IsContentAsAWhole()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page => TaggedPdf.Tag(page, StructureRole.Figure, () =>
        {
            page.PushLayer(new LayerParams(0.5f));
            TaggedPdf.Rect(page, 20);
            TaggedPdf.Rect(page, 30);
            page.PopLayer();
        }));
        Assert.AreEqual("Document(Figure[0])", TaggedPdf.Tree(file));
        Assert.AreEqual(1, ExportedPdf.Latin1(file).Split("BDC").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-PDF-342")]
    public void DestinationOfAPageWithoutAnElement_GivesItAnEmptySection()
    {
        using var output = new System.IO.MemoryStream();
        using var writer = new PdfDocumentWriter(output, TaggedPdf.Settings with { MajorVersion = 2, MinorVersion = 0 });
        writer.BeginDocument(new PowerSharp.Graphics.Backends.DocumentInfo());
        int second = writer.GetDestination(1, 1).Section;
        int first = writer.GetDestination(0, 0).Section;
        Assert.AreEqual(second, writer.GetDestination(0, 1).Section);
        writer.RenderPage(TaggedPdf.Page(static page => TaggedPdf.Rect(page, 5)), default);
        writer.RenderPage(TaggedPdf.Page(static page => TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 10))), default);
        _ = writer.WriteObject(values =>
        {
            values.BeginArray();
            values.WriteReference(first);
            values.EndArray();
        });
        writer.EndDocument();
        byte[] file = output.ToArray();

        Assert.AreEqual("Document(Sect P[0])", TaggedPdf.Tree(file));
        Assert.Contains("/S/Sect/", ExportedPdf.ObjectBody(file, first));
        Assert.Contains("/S/P/", ExportedPdf.ObjectBody(file, second));
    }

    [TestMethod]
    [Requirement("FR-PDF-334")]
    public void Pdf20_NamesTheNamespaceOfTheTypes()
    {
        byte[] file = TaggedPdf.Export(
            TaggedPdf.Settings with { MajorVersion = 2, MinorVersion = 0 },
            page => TaggedPdf.Tag(page, StructureRole.Note, () => TaggedPdf.Rect(page, 10)));
        Assert.AreEqual("Document(FENote[0])", TaggedPdf.Tree(file));
        string root = ExportedPdf.ObjectBody(file, TaggedPdf.Root(file));
        int space = int.Parse(root.Split("/Namespaces[")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        Assert.AreEqual("<</Type/Namespace/NS(http://iso.org/pdf2/ssn)>>", ExportedPdf.ObjectBody(file, space));
        Assert.AreEqual(space, TaggedPdf.Reference(TaggedPdf.Elements(file, "FENote")[0], "NS"));
    }

    [TestMethod]
    public void Notes_HaveUniqueIdentifiers()
    {
        byte[] file = TaggedPdf.Export(TaggedPdf.Settings, page =>
        {
            TaggedPdf.Tag(page, StructureRole.Note, () => TaggedPdf.Rect(page, 10));
            TaggedPdf.Tag(page, StructureRole.Note, () => TaggedPdf.Rect(page, 20));
        });
        List<string> notes = TaggedPdf.Elements(file, "Note");
        Assert.Contains("/ID(note-1)", notes[0]);
        Assert.Contains("/ID(note-2)", notes[1]);
        string tree = ExportedPdf.ObjectBody(file, TaggedPdf.Reference(ExportedPdf.ObjectBody(file, TaggedPdf.Root(file)), "IDTree"));
        Assert.Contains("(note-1)", tree);
        Assert.Contains("(note-2)", tree);
    }

    [TestMethod]
    public void ManyPages_SplitTheParentTree()
    {
        byte[] file = ExportedPdf.Export(
            Enumerable.Repeat(TaggedPdf.Page(static page => TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 10))), 200), TaggedPdf.Settings);
        ReachabilityCheck.AssertAllReachable(file);
        string text = ExportedPdf.Latin1(file);
        Assert.Contains("/Limits[0 63]", text);
        Assert.Contains("/ParentTreeNextKey 200", text);
        Assert.HasCount(200, TaggedPdf.Elements(file, "P"));
    }

    [TestMethod]
    [Requirement("FR-PDF-348")]
    public void Verify_FindsContentWithoutAnOwner()
    {
        var owner = new PdfStructureElement(new StructureTag(StructureRole.P), null, 0) { Page = 7 };
        var parents = new ParentTreeWriter();
        int key = parents.AddStream();
        int id = parents.AddContent(key, owner);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => parents.Verify([owner]));

        owner.Kids.Add(new StructureKid(null, id, 7));
        parents.Verify([owner]);
        owner.Page = 0;
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => parents.Verify([owner]));

        owner.Page = 7;
        owner.Kids.Add(new StructureKid(null, 1, 7));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => parents.Verify([owner]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => parents.AddContent(parents.AddObject(owner), owner));
    }

    [TestMethod]
    public void PackedFile_HasTheSameElements()
    {
        byte[] file = ExportedPdf.Export(
            [TaggedPdf.Page(static page => TaggedPdf.Tag(page, StructureRole.P, () => TaggedPdf.Rect(page, 10)))], ExportedPdf.Packed with { Tagged = true });
        Assert.IsTrue(ExportedPdf.TopLevelStreams(file).Any(static stream => ExportedPdf.Latin1(stream.Data).Contains("/Type/StructTreeRoot", StringComparison.Ordinal)));
    }
}
