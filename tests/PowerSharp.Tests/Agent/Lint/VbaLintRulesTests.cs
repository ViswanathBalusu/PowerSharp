// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.SecurityScanning;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL3301 to PSL3305 about macros (T33.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-204")]
public sealed class VbaLintRulesTests
{
    private const string AutoRun = "Sub Auto_Open()\r\nEnd Sub\r\n";
    private const string Tidy = "Sub Tidy()\r\nEnd Sub\r\n";
    private const string Dropper = "Sub Auto_Open()\r\n    Shell \"calc\"\r\nEnd Sub\r\n";

    private static Presentation With(string? source, string? link = null)
    {
        using Presentation deck = ScanDecks.Create();
        if (source is not null)
        {
            deck.EnsureVbaProject().Modules.AddStandardModule("Helpers").SourceCode += source;
        }

        if (link is not null)
        {
            deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Run").ClickAction = Hyperlink.RunMacro(link);
        }

        return ViewJson.Reload(deck, DocumentFormat.Pptm);
    }

    [TestMethod]
    public void Psl3301_AMacroThatRunsByItself_SuggestsToRemoveTheProject()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3301", Positive = static () => With(AutoRun), Negative = static () => With(Tidy), SuggestsFix = true });

        using Presentation deck = With(AutoRun);
        Assert.Contains("Helpers.Auto_Open", PackageRuleTests.Run(deck, "PSL3301").Single().Message);
        Assert.IsTrue(deck.IsVbaProjectUntouched);
    }

    [TestMethod]
    public void Psl3302_AMacroThatRunsByItselfAndStartsAProgram()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3302", Positive = static () => With(Dropper), Negative = static () => With(AutoRun) });

        // Without a message that quotes the code.
        using Presentation deck = With(Dropper);
        string message = PackageRuleTests.Run(deck, "PSL3302").Single().Message;
        Assert.Contains("Helpers:3", message);
        Assert.DoesNotContain("calc", message);
    }

    [TestMethod]
    public void Psl3302_GoesByTheSeverityOfTheOptions()
    {
        using Presentation deck = With("Sub Auto_Open()\r\n    Kill \"a.txt\"\r\nEnd Sub\r\n");
        var report = MacroRiskReport.Analyze(deck.VbaProject!);
        MacroSeverity highest = report.Findings.Where(static finding => finding.Category != MacroCategory.AutoExec).Max(static finding => finding.Severity);

        Assert.HasCount(1, PackageRuleTests.Run(deck, "PSL3302", new LintOptions { Vba = new VbaLintOptions { MinCapabilitySeverity = highest } }));
        if (highest < MacroSeverity.High)
        {
            Assert.HasCount(0, PackageRuleTests.Run(deck, "PSL3302", new LintOptions { Vba = new VbaLintOptions { MinCapabilitySeverity = highest + 1 } }));
        }
    }

    [TestMethod]
    public void Psl3303_MacrosWithoutASignature()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3303", Positive = static () => With(Tidy), Negative = static () => With(null) });
    }

    [TestMethod]
    public void Psl3304_ALinkToAMacroThatIsNotThere()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3304", Positive = static () => With(Tidy, "Gone"), Negative = static () => With(Tidy, "Tidy") });
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3304", Positive = static () => With(null, "Gone"), Negative = static () => With(null) });
    }

    [TestMethod]
    public void Psl3305_ATargetWithoutMacros()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3305",
            Positive = static () => With(Tidy),
            Negative = static () => With(null),
            Options = new LintOptions { TargetFormats = [DocumentFormat.Odp, DocumentFormat.Pptm] },
        });
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3305",
            Positive = static () => Converted(DocumentFormat.Pptx),
            Negative = static () => With(Tidy),
        });
    }

    private static Presentation Converted(DocumentFormat format)
    {
        using Presentation deck = ScanDecks.Create();
        Presentation loaded = ViewJson.Reload(deck, format);
        loaded.EnsureVbaProject().Modules.AddStandardModule("Helpers").SourceCode += Tidy;
        return loaded;
    }
}
