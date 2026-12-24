// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the checks of ActiveX controls and external links (T40.26.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
public sealed class ActiveContentCheckTests
{
    [TestMethod]
    public void AnActiveXControl_IsListedWithItsClass()
    {
        using Presentation deck = ScanDecks.Create();
        _ = deck.Slides[0].Controls.AddWindowsMediaPlayer(ScanDecks.Box, new Uri("https://example.com/film.wmv"));

        SecurityFinding finding = deck.Scan(SecurityCheck.ActiveXControls).Findings.Single();
        using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));

        Assert.AreEqual("security.activeXControl", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        Assert.AreEqual("{6BF52A52-394A-11D3-B153-00C04F79FAA6}", finding.Value("classId"));
        Assert.AreEqual("{6BF52A52-394A-11D3-B153-00C04F79FAA6}", loaded.Scan(SecurityCheck.ActiveXControls).Findings.Single().Value("classId"));
    }

    [TestMethod]
    [DataRow("http://example.com/a?token=payload", "http")]
    [DataRow("HTTP://example.com/payload", "http")]
    [DataRow("ftp://example.com/payload", "ftp")]
    [DataRow("payload.html", "relative")]
    [DataRow("ms-word:ofe|u|https://example.com/payload", "ms-word")]
    public void AHyperlinkWithoutHttps_IsPsl4032_AndTheAddressIsNotShown(string address, string scheme)
    {
        using Presentation deck = ScanDecks.WithLink("More", address);

        SecurityFinding finding = deck.Scan(SecurityCheck.ExternalLinks).Findings.Single();

        Assert.AreEqual("PSL4032", finding.RuleId);
        Assert.AreEqual(scheme, finding.Value("scheme"));
        Assert.DoesNotContain("payload", finding.Message + string.Concat(finding.Values));
    }

    [TestMethod]
    [DataRow("https://example.com/", "https")]
    [DataRow("mailto:info@example.com", "mailto")]
    [DataRow("tel:+15550100", "tel")]
    public void AnOrdinaryLink_IsOnlyListed(string address, string scheme)
    {
        using Presentation deck = ScanDecks.WithLink("More", address);

        SecurityFinding finding = deck.Scan(SecurityCheck.ExternalLinks).Findings.Single();

        Assert.AreEqual("security.externalLink", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        Assert.AreEqual(scheme, finding.Value("scheme"));
        Assert.AreEqual("1", finding.Value("count"));
    }

    [TestMethod]
    public void LinkedObjects_AreListedWithTheirSchemes_AlsoAfterALoad()
    {
        using Presentation deck = ScanDecks.Create();
        deck.Slides[0].Shapes.Shapes.Add(new OleObjectFrame(new LinkedOle(new Uri("file:///c:/data/payload.xlsx"), false)) { ProgId = "Excel.Sheet.12" });

        SecurityFinding finding = deck.Scan(SecurityCheck.ExternalLinks).Findings.Single();
        using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));

        Assert.AreEqual("PSL4032", finding.RuleId);
        Assert.AreEqual("file", finding.Value("scheme"));
        Assert.AreEqual("linked object", finding.Value("kind"));
        loaded.AssertRules(SecurityCheck.ExternalLinks, "PSL4032");
    }

    [TestMethod]
    public void ALinkedPicture_IsListed()
    {
        using Presentation source = ScanDecks.Create();
        byte[] file = ObjectDecks.WithShapes(
            ObjectDecks.Save(source),
            "<p:pic><p:nvPicPr><p:cNvPr id=\"9\" name=\"Linked\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:link=\"rIdPic\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
                + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>",
            ObjectDecks.Relationship("rIdPic", ObjectDecks.ImageType, "http://example.com/pixel.png", isExternal: true));
        using Presentation deck = ObjectDecks.Load(file);

        SecurityFinding finding = deck.Scan(SecurityCheck.ExternalLinks).Findings.Single();

        Assert.AreEqual("PSL4032", finding.RuleId);
        Assert.AreEqual("linked picture", finding.Value("kind"));
        Assert.HasCount(1, finding.Refs);
    }

    [TestMethod]
    public void ADeckWithoutLinks_HasNoFinding()
    {
        using Presentation deck = ScanDecks.Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "http://example.com is only text");
        box.ClickAction = Hyperlink.NextSlide;

        Assert.IsEmpty(deck.ScanSecurity().Findings);
    }
}
