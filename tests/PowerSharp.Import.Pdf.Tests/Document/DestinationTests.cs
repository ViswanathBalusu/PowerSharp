// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Document;

/// <summary>Tests of <see cref="NameTree"/> and <see cref="Destinations"/> (T31.06.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-105")]
public sealed class DestinationTests
{
    private static PdfTestDocument Open()
    {
        return PdfTestDocument.Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests 5 0 R /Names << /Dests 6 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] >>",
            "<< /Type /Page >>",
            "<< /Type /Page >>",
            "<< /old [4 0 R /Fit] /viaName /old /loop /loop /number [1 /Fit] /far [7 /Fit] >>",
            "<< /Kids [7 0 R 8 0 R 6 0 R] >>",
            "<< /Limits [(x) (y)] /Names [(b) [3 0 R /XYZ 0 0 0] (a) 9 0 R 5 5 (c) (a) (a) [3 0 R] (odd)] >>",
            "<< /Kids [7 0 R << /Names [(d) (e) (e) (d) (none) null] >>] >>",
            "<< /D [4 0 R /XYZ null 700 null] >>");
    }

    [TestMethod]
    [DataRow("[4 0 R /Fit]", 1)]
    [DataRow("<< /D [3 0 R /Fit] >>", 0)]
    [DataRow("9 0 R", 1)]
    [DataRow("/old", 1)]
    [DataRow("/viaName", 1)]
    [DataRow("(old)", 1)]
    [DataRow("(a)", 1)]
    [DataRow("(b)", 0)]
    [DataRow("(c)", 1)]
    [DataRow("/b", 0)]
    [DataRow("/number", 1)]
    [DataRow("/far", null)]
    [DataRow("/loop", null)]
    [DataRow("(d)", null)]
    [DataRow("(none)", null)]
    [DataRow("(missing)", null)]
    [DataRow("[]", null)]
    [DataRow("[5 0 R /Fit]", null)]
    [DataRow("[-1 /Fit]", null)]
    [DataRow("null", null)]
    [DataRow("12", null)]
    public void Destinations_LeadToPages(string destination, int? expected)
    {
        using PdfTestDocument document = Open();
        Assert.AreEqual(expected, document.Document.Destinations.Resolve(document.Context.Parse(destination)));
    }

    [TestMethod]
    public void ACyclicNameTree_IsReadOnce()
    {
        using PdfTestDocument document = Open();
        Dictionary<string, PdfObject> names = NameTree.Read(document.Store, new PdfReference(6, 0));

        Assert.AreEqual("a b c d e none", string.Join(' ', names.Keys.Order()));
        Assert.AreEqual("9 0 R", names["a"].ToString(), "The first of equal names counts.");
        Assert.AreEqual(2, document.Count("PS3104"), "The root and object 7 come again.");
    }

    [TestMethod]
    public void DocumentsWithoutNames_HaveNoNamedDestinations()
    {
        using var document = PdfTestDocument.Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [] >>");
        Assert.IsNull(document.Document.Destinations.Resolve(document.Context.Parse("(a)")));
        Assert.IsNull(document.Document.Destinations.Resolve(document.Context.Parse("/a")));
        Assert.IsNull(document.Document.Destinations.Resolve(null));
    }
}
