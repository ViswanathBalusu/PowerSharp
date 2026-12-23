// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Annotations;

/// <summary>Tests of <see cref="LinkAnnotations"/> (T31.14.05). The document has the pages 3 and 4; links are on the first one.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-260")]
[Requirement("FR-IMP-262")]
public sealed class LinkAnnotationTests
{
    private static IReadOnlyList<PdfLink> Read(string annotations, Action<PdfTestDocument, Actions>? check = null, Predicate<int>? isImported = null, string catalog = "", string[]? schemes = null)
    {
        using var document = PdfTestDocument.Open(
            $"<< /Type /Catalog /Pages 2 0 R /Dests << /Second [4 0 R /Fit] >> {catalog} >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 100] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{annotations}] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var actions = new Actions(document.Store);
        IReadOnlyList<PdfLink> links = new LinkAnnotations(document.Document, actions).Read(document.Document.Pages.Pages[0], isImported, schemes);
        check?.Invoke(document, actions);
        return links;
    }

    private static string Link(string entries)
    {
        return $"<< /Subtype /Link /Rect [30 20 10 10] {entries} >>";
    }

    private static string Uri(string address)
    {
        return Link($"/A << /S /URI /URI ({address}) >>");
    }

    private static string Text(PdfLink link)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{link.Kind} {link.Address}{(link.PageIndex >= 0 ? link.PageIndex : null)}").Trim();
    }

    [TestMethod]
    [DataRow("/A << /S /URI /URI (https://example.org/a?b=c#d) >>", "External https://example.org/a?b=c#d")]
    [DataRow("/A << /S /GoTo /D [4 0 R /XYZ 0 0 0] >>", "Page 1")]
    [DataRow("/A << /S /GoTo /D /Second >>", "Page 1")]
    [DataRow("/Dest [3 0 R /Fit]", "Page 0")]
    [DataRow("/A << /S /Named /N /NextPage >>", "NextPage")]
    [DataRow("/A << /S /Named /N /PrevPage >>", "PreviousPage")]
    [DataRow("/A << /S /Named /N /FirstPage >>", "FirstPage")]
    [DataRow("/A << /S /Named /N /LastPage >>", "LastPage")]
    public void EachKindOfTarget_IsRead(string entries, string expected)
    {
        PdfLink link = Read(Link(entries), static (document, _) => Assert.AreEqual(0, document.Count("PS3115") + document.Count("PS3121"))).Single();
        Assert.AreEqual(expected, Text(link));
        Assert.AreEqual(new PdfRectangle(10, 10, 30, 20), link.Bounds);
        Assert.IsEmpty(link.Areas);
    }

    [TestMethod]
    [DataRow("http://a.example", true)]
    [DataRow("HTTPS://a.example", true)]
    [DataRow(" mailto:someone@example.org ", true)]
    [DataRow("javascript:alert\\(1\\)", false)]
    [DataRow("file:///c:/x", false)]
    [DataRow("java\\nscript:x", false)]
    [DataRow("https://a.example/\\001", false)]
    [DataRow("page.html", false)]
    [DataRow("//a.example/x", false)]
    [DataRow("1http://a.example", false)]
    [DataRow("", false)]
    public void OnlyAllowedSchemes_AreKept(string address, bool kept)
    {
        IReadOnlyList<PdfLink> links = Read(Uri(address), (document, _) => Assert.AreEqual(kept ? 0 : 1, document.Count("PS3121")));
        Assert.HasCount(kept ? 1 : 0, links);
    }

    [TestMethod]
    public void TheAllowedSchemes_CanBeSet()
    {
        IReadOnlyList<PdfLink> links = Read(Uri("ftp://a.example/") + Uri("http://a.example/"), schemes: ["ftp"]);
        Assert.AreEqual("External ftp://a.example/", Text(links.Single()));
    }

    [TestMethod]
    public void RelativeAddresses_UseTheBaseOfTheDocument()
    {
        Assert.AreEqual("External https://a.example/b/page.html", Text(Read(Uri("page.html"), catalog: "/URI << /Base (https://a.example/b/) >>").Single()));
        Assert.IsEmpty(Read(Uri("page.html"), catalog: "/URI << /Base (file:///c:/) >>"));
    }

    [TestMethod]
    public void LinksToOtherPages_AreDropped()
    {
        IReadOnlyList<PdfLink> links = Read(
            Link("/Dest [3 0 R]") + Link("/Dest [4 0 R]") + Link("/Dest /Missing"), static (document, _) => Assert.AreEqual(2, document.Count("PS3115")), static index => index == 0);
        Assert.AreEqual("Page 0", Text(links.Single()));
    }

    [TestMethod]
    public void OtherActions_AreIgnoredOncePerKind()
    {
        IReadOnlyList<PdfLink> links = Read(
            Link("/A << /S /Launch /F (x.exe) >>") + Link("/A << /S /Launch >>") + Link("/A << /S /GoToR /D [0] >>") + Link("/A << /S /Named /N /Print >>")
            + Link("/A << /S /URI /URI (http://a.example) /Next << /S /JavaScript >> >>"),
            static (document, actions) =>
            {
                Assert.AreEqual("GoToR JavaScript Launch Named", string.Join(' ', actions.Ignored));
                Assert.AreEqual(4, document.Count("PS3121"));
            });
        Assert.HasCount(1, links);
    }

    [TestMethod]
    [DataRow("/F 2")]
    [DataRow("/F 32")]
    [DataRow("/Rect [1 1 1 1]")]
    public void LinksThatCannotBeSeen_AreLeftOut(string entries)
    {
        Assert.IsEmpty(Read($"<< /Subtype /Link /Dest [3 0 R] {(entries.Contains("Rect", StringComparison.Ordinal) ? string.Empty : "/Rect [0 0 9 9]")} {entries} >> << /Subtype /Text /Rect [0 0 9 9] /Dest [3 0 R] >> 7"));
    }

    [TestMethod]
    [DataRow("10 20 30 20 10 10 30 10", "10,20 30,20 30,10 10,10", DisplayName = "Rows, as most files write them")]
    [DataRow("10 10 30 10 30 20 10 20", "10,10 30,10 30,20 10,20", DisplayName = "Around, as the standard says")]
    [DataRow("10 10 30 10 30 20 10 25", "", DisplayName = "Outside of the rectangle")]
    [DataRow("10 10 30 10 30 20", "", DisplayName = "Not four corners")]
    public void Areas_GoAroundTheirCorners(string quads, string expected)
    {
        PdfLink link = Read(Link($"/Dest [3 0 R] /QuadPoints [{quads}]")).Single();
        Assert.AreEqual(expected, string.Join(' ', link.Areas.Select(static p => string.Create(CultureInfo.InvariantCulture, $"{p.X},{p.Y}"))));
    }
}
