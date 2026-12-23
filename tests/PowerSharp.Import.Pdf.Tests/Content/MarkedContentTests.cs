// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of marked content and of the dispatch of XObjects and shadings (T31.07.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-129")]
[Requirement("FR-IMP-130")]
[Requirement("FR-IMP-131")]
public sealed class MarkedContentTests
{
    private const string Paint = " 0 0 9 9 re f ";

    [TestMethod]
    public void Properties_AreAttachedToMarks()
    {
        using var run = new PdfContentRun(
            Paint + "/P << /MCID 3 /Lang (en) >> BDC" + Paint + "/Span /Props BDC" + Paint + "EMC /Artifact BMC" + Paint + "/Span BMC" + Paint + "EMC EMC EMC" + Paint,
            "/Properties << /Props << /ActualText (fi) /Alt (alt) /E (expanded) /Lang (de) >> >>");
        MarkedContentScope?[] scopes = [.. run.Page.Marks.Select(static mark => mark.Scope)];

        Assert.IsNull(scopes[0]);
        Assert.AreEqual(("P", 3, "en", false), (scopes[1]!.Tag.Text, scopes[1]!.Mcid, scopes[1]!.Language, scopes[1]!.IsArtifact));
        MarkedContentScope span = scopes[2]!;
        Assert.AreEqual(("Span", 3, "de", "fi", "alt", "expanded"), (span.Tag.Text, span.Mcid, span.Language, span.ActualText, span.Alternate, span.Expansion));
        Assert.AreSame(scopes[1], span.Parent);
        Assert.IsTrue(scopes[3]!.IsArtifact);
        Assert.IsTrue(scopes[4]!.IsArtifact, "Everything inside of an artifact.");
        Assert.AreEqual("en", scopes[4]!.Language);
        Assert.IsNull(scopes[5]);
        run.AssertReported();
    }

    [TestMethod]
    [DataRow("EMC EMC", 2)]
    [DataRow("/A BMC /B BMC", 2)]
    [DataRow("/A BMC EMC EMC", 1)]
    public void UnbalancedSequences_AreTolerated(string content, int recovered)
    {
        using var run = new PdfContentRun(content + Paint);
        Assert.HasCount(1, run.Page.Marks);
        run.AssertReported(("PS3104", recovered));
    }

    [TestMethod]
    public void MissingProperties_KeepTheSequence()
    {
        using var run = new PdfContentRun("/P /Missing BDC" + Paint + "EMC" + Paint);
        Assert.AreEqual("P", run.Page.Marks[0].Scope!.Tag.Text);
        Assert.IsNull(run.Page.Marks[1].Scope);
        run.AssertReported(("PS3107", 1));
    }

    [TestMethod]
    public void DeepSequences_AreCounted()
    {
        const int Depth = 1000;
        string content = string.Concat(Enumerable.Repeat("/A BMC ", Depth)) + Paint + string.Concat(Enumerable.Repeat("EMC ", Depth)) + Paint;
        using var run = new PdfContentRun(content);
        Assert.IsNotNull(run.Page.Marks[0].Scope);
        Assert.IsNull(run.Page.Marks[1].Scope);
        run.AssertReported(("PS3104", Depth - MarkedContentStack.MaxDepth));
    }

    [TestMethod]
    public void Points_AreKeptWithTheirPlace()
    {
        using var run = new PdfContentRun("/A MP" + Paint + "/B << /X 1 >> DP");
        Assert.AreEqual("A 0 B 1", string.Join(' ', run.Page.Points.Select(static point => $"{point.Tag.Text} {point.MarkIndex}")));
        Assert.AreEqual("<</X 1>>", PdfOpenContext.Text(run.Page.Points[1].Properties!));
    }

    [TestMethod]
    public void HiddenOptionalContent_IsSkipped()
    {
        // Object 5 is a hidden group; the image 6 and the form 7 are in it, and the form 8 is not.
        (string, byte[]?)[] objects = PdfTestDocument.PageObjects(
            System.Text.Encoding.ASCII.GetBytes("/OC /Off BDC" + Paint + "/P BMC" + Paint + "/Shown Do EMC EMC /Off Do /Form Do /OC /On BDC /Shown Do EMC"),
            "/Properties << /Off 5 0 R /On 9 0 R >> /XObject << /Off 6 0 R /Form 7 0 R /Shown 8 0 R >>",
            ("<< /Type /OCG >>", null),
            ("<< /Subtype /Image /OC 5 0 R >>", []),
            ("<< /Subtype /Form /OC 5 0 R >>", "0 0 1 1 re f"u8.ToArray()),
            ("<< /Subtype /Form >>", "0 0 2 2 re f"u8.ToArray()),
            ("<< /Type /OCG >>", null));
        objects[0] = ("<< /Type /Catalog /Pages 2 0 R /OCProperties << /D << /OFF [5 0 R] >> >> >>", null);
        using var document = PdfTestDocument.Open(null, objects);
        PageContent content = new ContentInterpreter(document.Document).Interpret(document.Document.Pages.Pages.Single());

        Assert.AreEqual(new PdfRectangle(0, 0, 2, 2), ((PathMark)content.Marks.Single()).Path.Bounds);
        Assert.AreEqual(5, document.Count("PS3116"), "Two paths, the path of a form in the sequence, the image and the form.");
    }

    [TestMethod]
    public void XObjects_AreDispatched()
    {
        using var run = new PdfContentRun(
            "q 10 0 0 20 5 6 cm 1 0 0 rg /Im Do Q /Fm Do /Ps Do /Missing Do /Bare Do BI /W 1 /H 1 /CS /G ID x EI /S sh /None sh",
            "/XObject << /Im 5 0 R /Fm 6 0 R /Ps 7 0 R /Bare 8 0 R >> /Shading << /S << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] /Function << /FunctionType 2 /Domain [0 1] /N 1 >> >> >>",
            null,
            ("<< /Subtype /Image /Width 1 >>", [1]),
            ("<< /Subtype /Form /Matrix [2 0 0 2 1 1] /Resources << /XObject << /Im 5 0 R >> >> >>", "/Im Do"u8.ToArray()),
            ("<< /Subtype /PS >>", []),
            ("<< /BBox [0 0 9 9] >>", "0 0 1 1 re f"u8.ToArray()));

        Assert.AreEqual("ImageMark ImageMark PathMark ImageMark ShadingMark", string.Join(' ', run.Page.Marks.Select(static mark => mark.GetType().Name)));
        var first = (ImageMark)run.Page.Marks[0];
        Assert.AreEqual(new PdfMatrix(10, 0, 0, 20, 5, 6), first.Matrix);
        Assert.AreEqual((5, 255), (first.Stream!.Reference!.ObjectNumber, first.Paint.Color.R));
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 1, 1), ((ImageMark)run.Page.Marks[1]).Matrix);
        var inline = (ImageMark)run.Page.Marks[3];
        Assert.IsNull(inline.Stream);
        Assert.AreEqual((byte)'x', inline.InlineData.Span[0]);
        run.AssertReported(("PS3107", 3));
    }

    [TestMethod]
    public void Forms_AreBounded()
    {
        // A form that paints itself, and one that uses the resources of the page.
        using var run = new PdfContentRun(
            "/Loop Do /Bare Do",
            "/XObject << /Loop 5 0 R /Bare 6 0 R /Im 7 0 R >>",
            null,
            ("<< /Subtype /Form /Resources << /XObject << /Loop 5 0 R >> >> >>", "0 0 1 1 re f /Loop Do"u8.ToArray()),
            ("<< /Subtype /Form >>", "/Im Do"u8.ToArray()),
            ("<< /Subtype /Image >>", []));
        Assert.HasCount(2, run.Page.Marks);
        run.AssertReported(("PS3104", 1));

        // Object 5 paints 6, 6 paints 7, and so on.
        (string, byte[]?)[] chain = [.. Enumerable.Range(5, 6).Select(static number =>
            ($"<< /Subtype /Form /Resources << /XObject << /X {number + 1} 0 R >> >> >>", (byte[]?)"0 0 1 1 re f /X Do"u8.ToArray()))];
        using var deep = new PdfContentRun("/X Do", "/XObject << /X 5 0 R >>", new PdfImportLimits { MaxFormDepth = 4 }, chain);
        Assert.HasCount(4, deep.Page.Marks);
        deep.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    public void FormsThatMultiply_EndWithTheLimitOfOperators()
    {
        (string, byte[]?)[] chain = [.. Enumerable.Range(5, 30).Select(static number =>
            ($"<< /Subtype /Form /Resources << /XObject << /X {number + 1} 0 R >> >> >>", (byte[]?)"/X Do /X Do"u8.ToArray()))];
        using var run = new PdfContentRun("/X Do", "/XObject << /X 5 0 R >>", new PdfImportLimits { MaxOperatorsPerPage = 100_000 }, chain);
        Assert.AreEqual(100_000, run.Page.OperatorCount);
        Assert.IsTrue(run.Page.IsTruncated);
    }
}
