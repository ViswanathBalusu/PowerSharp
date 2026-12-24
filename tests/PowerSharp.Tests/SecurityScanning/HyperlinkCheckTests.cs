// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of the checks of hyperlinks (T40.26.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-200")]
public sealed class HyperlinkCheckTests
{
    [TestMethod]
    [DataRow("javascript:alert(1)", "javascript")]
    [DataRow("JavaScript:alert(1)", "javascript")]
    [DataRow("  javascript:alert(1)", "javascript")]
    [DataRow("java\tscript:alert(1)", "javascript")]
    [DataRow("java%73cript:alert(1)", "javascript")]
    [DataRow("java%2573cript:alert(1)", "javascript")]
    [DataRow("javascript%3Aalert(1)", "javascript")]
    [DataRow("%6Aavascript%3Aalert(1)", "javascript")]
    [DataRow("vbscript:MsgBox(1)", "vbscript")]
    [DataRow("VBScript:MsgBox(1)", "vbscript")]
    [DataRow("data:text/html,payload", "data")]
    [DataRow("file:///c:/tools/payload", "file")]
    [DataRow("FILE://server/share/payload", "file")]
    [DataRow("fil%65:///c:/payload", "file")]
    [DataRow(@"\\server\share\payload", "file")]
    [DataRow(@"C:\payload", "file")]
    public void AScriptOrAFile_IsPsl4033_AlsoWhenItIsDisguised(string address, string scheme)
    {
        using Presentation deck = ScanDecks.WithLink("More", address);

        SecurityFinding finding = deck.Scan(SecurityCheck.Hyperlinks).Findings.Single();

        Assert.AreEqual("PSL4033", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Error, finding.Severity);
        Assert.AreEqual(scheme, finding.Value("scheme"));
        Assert.DoesNotContain("payload", finding.Message);
        Assert.IsEmpty(deck.Rules(SecurityCheck.ExternalLinks), "The link is reported once.");
    }

    [TestMethod]
    [DataRow("https://example.com/javascript:void")]
    [DataRow("https://example.com/?next=file%3A%2F%2F%2Fetc")]
    [DataRow("chapter%3A2.html")]
    [DataRow("#top")]
    public void AnAddressThatOnlyContainsAScheme_IsNotFlagged(string address)
    {
        using Presentation deck = ScanDecks.WithLink("More", address);

        Assert.IsEmpty(deck.Rules(SecurityCheck.Hyperlinks));
    }

    [TestMethod]
    [DataRow("www.example.com", "https://evil.test/", "www.example.com", "evil.test")]
    [DataRow("https://example.com/login", "https://example.com.evil.test/login", "example.com", "example.com.evil.test")]
    [DataRow("Sign in at www.example.com now", "https://evil.test/", "www.example.com", "evil.test")]
    [DataRow("example.com", "https://example.com@evil.test/", "example.com", "evil.test")]
    [DataRow("example.com", "https://ex\u0430mple.com/", "example.com", "xn--exmple-4nf.com")]
    [DataRow("ex\u0430mple.com", "https://example.com/", "xn--exmple-4nf.com", "example.com")]
    [DataRow("exa\u200Bmple.com", "https://evil.test/", "example.com", "evil.test")]
    [DataRow("example\u3002com", "https://evil.test/", "example.com", "evil.test")]
    [DataRow("example.com", "https://notexample.com/", "example.com", "notexample.com")]
    public void ATextWithAnotherDomain_IsPsl4034(string text, string address, string shown, string target)
    {
        using Presentation deck = ScanDecks.WithLink(text, address);

        SecurityFinding finding = deck.Scan(SecurityCheck.Hyperlinks).Findings.Single();

        Assert.AreEqual("PSL4034", finding.RuleId);
        Assert.AreEqual(shown, finding.Value("shownHost"));
        Assert.AreEqual(target, finding.Value("targetHost"));
    }

    [TestMethod]
    [DataRow("www.example.com", "https://example.com/")]
    [DataRow("EXAMPLE.com", "https://www.example.com/start")]
    [DataRow("example.com", "https://docs.example.com/")]
    [DataRow("b\u00FCcher.example.com", "https://xn--bcher-kva.example.com/")]
    [DataRow("Read more", "https://evil.test/")]
    [DataRow("Annual report.docx", "https://example.com/x")]
    [DataRow("deck.pptx", "https://example.com/x")]
    [DataRow("ASP.NET", "https://example.com/x")]
    [DataRow("Node.js", "https://example.com/x")]
    [DataRow("Version 1.2", "https://example.com/x")]
    [DataRow("info@example.com", "mailto:info@example.com")]
    public void AMatchingDomain_OrATextWithoutOne_IsNotFlagged(string text, string address)
    {
        using Presentation deck = ScanDecks.WithLink(text, address);

        Assert.IsEmpty(deck.Rules(SecurityCheck.Hyperlinks));
    }

    [TestMethod]
    public void ALinkThatFormattingSplits_IsReadAsOneText()
    {
        using Presentation deck = ScanDecks.WithLink("example", "https://evil.test/");
        AutoShape box = deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().Last();
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        Run second = paragraph.AppendRun(".com");
        second.Properties.Bold = true;
        second.Properties.ClickHyperlink = Hyperlink.ToUrl("https://evil.test/");

        SecurityFinding finding = deck.Scan(SecurityCheck.Hyperlinks).Findings.Single();

        Assert.AreEqual("example.com", finding.Value("shownHost"));
    }

    [TestMethod]
    public void ALinkOfAShape_IsComparedWithItsText()
    {
        using Presentation deck = ScanDecks.Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "example.com");
        box.ClickAction = Hyperlink.ToUrl("https://evil.test/");

        deck.AssertRules(SecurityCheck.Hyperlinks, "PSL4034");
    }

    [TestMethod]
    public void ProgramsMacrosAndLayouts_AreCovered()
    {
        using Presentation source = ScanDecks.Create();
        source.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "a").ClickAction = Hyperlink.RunProgram(@"C:\tools\run.exe");
        source.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "b").HoverAction = Hyperlink.RunMacro("Work");
        source.Layouts[^1].Shapes.Shapes.AddTextBox(ScanDecks.Box, "c").ClickAction = Hyperlink.ToUrl("file:///c:/x");
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptm);
        using Presentation loaded = ObjectDecks.Load(file.ToArray());

        string[] expected = ["PSL4033", "PSL4033", "security.macroLink"];
        source.AssertRules(SecurityCheck.Hyperlinks, expected);
        loaded.AssertRules(SecurityCheck.Hyperlinks, expected);
    }
}
