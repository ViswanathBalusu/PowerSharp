// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>PSL0711 (T07.21.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-405")]
public sealed class PersonalDataRuleTests
{
    [TestMethod]
    public void CreatorEditorAndAuthors_AreCounted_AndTheFixRemovesTheirInformationOnSave()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL0711",
            Positive = Personal,
            Negative = () =>
            {
                Presentation presentation = Personal();
                presentation.Settings.RemovePersonalInfoOnSave = true;
                return presentation;
            },
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void TheFinding_DoesNotRepeatTheNames()
    {
        using Presentation presentation = Personal();
        LintOptions options = new LintOptions { OnlyEnabledRules = true }.WithRule("PSL0711", new LintRuleSettings { Enabled = true });

        LintFinding finding = new DeckLinter().Lint(presentation, options).Findings.Single();

        Assert.DoesNotContain("Ada", finding.Message);
        Assert.DoesNotContain("Grace", finding.Message);
    }

    private static Presentation Personal()
    {
        Presentation presentation = Deck();
        presentation.Properties.Core.Creator = "Grace";
        presentation.Properties.Core.LastModifiedBy = "Grace";
        _ = presentation.CommentAuthors.Add("Ada", "A");
        return presentation;
    }
}
