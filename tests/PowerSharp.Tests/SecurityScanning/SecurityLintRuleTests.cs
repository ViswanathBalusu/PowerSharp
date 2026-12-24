// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Objects;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Tests of PSL4030 to PSL4034 (T40.26.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-202")]
[Requirement("FR-ENH-912")]
[Requirement("TR-ENH-018")]
public sealed class SecurityLintRuleTests
{
    [TestMethod]
    public void PSL4030_AMacroThatStartsOnItsOwn()
    {
        Verify("PSL4030", "macros", static () => WithMacro("Sub Auto_Open()\r\nMsgBox \"payload\"\r\nEnd Sub"), static () => WithMacro("Sub Work()\r\nEnd Sub"));
    }

    [TestMethod]
    public void PSL4031_AProgramInAPackage()
    {
        Verify("PSL4031", "oleExecutables", static () => ScanDecks.WithFile([0x4D, 0x5A, 0, 0], "a.bin"), static () => ScanDecks.WithFile("payload"u8.ToArray(), "a.txt"));
    }

    [TestMethod]
    public void PSL4032_ALinkWithoutEncryption()
    {
        Verify("PSL4032", "externalLinks", static () => WithLinkedObject("http://example.com/a.xlsx"), static () => WithLinkedObject("https://example.com/a.xlsx"));
    }

    [TestMethod]
    [DataRow("javascript:alert('payload')")]
    [DataRow("vbscript:MsgBox(\"payload\")")]
    [DataRow("file:///c:/payload.exe")]
    public void PSL4033_AScriptOrAFile(string url)
    {
        Verify("PSL4033", "unsafeLinks", () => ScanDecks.WithLink("Click", url), static () => ScanDecks.WithLink("Click", "https://example.com/"));
    }

    [TestMethod]
    public void PSL4034_ATextThatShowsAnotherDomain()
    {
        Verify("PSL4034", "unsafeLinks", static () => ScanDecks.WithLink("www.example.com", "https://evil.test/payload"), static () => ScanDecks.WithLink("www.example.com", "https://example.com/a"));
    }

    private static void Verify(string rule, string category, Func<Presentation> positive, Func<Presentation> negative)
    {
        var kit = LintTestKit.For();
        kit.Verify(new LintFixture { RuleId = rule, Positive = positive, Negative = negative, SuggestsFix = true });
        using Presentation deck = positive();
        LintFinding[] findings = [.. kit.Linter.Lint(deck).Findings.Where(finding => finding.RuleId == rule)];

        Assert.IsNotEmpty(findings);
        foreach (LintFinding finding in findings)
        {
            Assert.AreEqual(category, ((SanitizeDocumentOperation)finding.SuggestedOps.Single()).Categories.Single());
            Assert.DoesNotContain("payload", finding.Message);
            Assert.DoesNotContain("payload", string.Concat(finding.Values));
        }
    }

    private static Presentation WithMacro(string source)
    {
        Presentation deck = ScanDecks.Create();
        deck.EnsureVbaProject().Modules.AddStandardModule("Start").SourceCode = source;
        return deck;
    }

    private static Presentation WithLinkedObject(string address)
    {
        Presentation deck = ScanDecks.Create();
        deck.Slides[0].Shapes.Shapes.Add(new OleObjectFrame(new LinkedOle(new Uri(address), false)) { ProgId = "Excel.Sheet.12" });
        return deck;
    }
}
