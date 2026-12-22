// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// The lint fixture harness (T38.04.08) with a fake rule that reports shapes named "S" and suggests renaming them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-163")]
[Requirement("TR-AIX-004")]
public sealed class LintTestKitTests
{
    private const string Rule = "PSL3801";

    [TestMethod]
    public void Verify_FixThatClearsTheFinding_Passes()
    {
        Kit(Fix.Clears).Verify(Fixture(suggestsFix: true));
    }

    [TestMethod]
    public void Verify_NoFixDeclaredAndNoneSuggested_Passes()
    {
        Kit(Fix.None).Verify(Fixture(suggestsFix: false));
    }

    [TestMethod]
    public void Verify_FixThatChangesNothingThatIsMeasured_Fails()
    {
        AssertFails(Kit(Fix.Useless), Fixture(suggestsFix: true), "neither clear nor reduce");
    }

    [TestMethod]
    public void Verify_FixThatLowersTheMeasure_Passes()
    {
        // The useless fix renames "S" to "SS", so the length grows from 1 to 2: with the negated length as the measure it gets closer.
        Kit(Fix.Useless).Verify(Fixture(suggestsFix: true) with { Measure = static finding => -finding.Values[0].Number!.Value });
    }

    [TestMethod]
    public void Verify_NegativeFixtureWithAFinding_Fails()
    {
        AssertFails(Kit(Fix.Clears), Fixture(suggestsFix: true) with { Negative = static () => ProbeEngine.Deck() }, "negative fixture");
    }

    [TestMethod]
    public void Verify_PositiveFixtureWithoutAFinding_Fails()
    {
        AssertFails(Kit(Fix.Clears), Fixture(suggestsFix: true) with { Positive = static () => ProbeEngine.Deck(0) }, "has no finding");
    }

    [TestMethod]
    public void Verify_SuggestionsThatDoNotMatchTheDeclaration_Fail()
    {
        AssertFails(Kit(Fix.Clears), Fixture(suggestsFix: false), "set SuggestsFix");
        AssertFails(Kit(Fix.None), Fixture(suggestsFix: true), "no suggested operations");
    }

    [TestMethod]
    public void Verify_RuleThatIsNotRegistered_Fails()
    {
        AssertFails(Kit(Fix.Clears), Fixture(suggestsFix: true) with { RuleId = "PSL3803" }, "was not checked");
    }

    private static void AssertFails(LintTestKit kit, LintFixture fixture, string part)
    {
        AssertFailedException exception = Assert.ThrowsExactly<AssertFailedException>(() => kit.Verify(fixture));
        StringAssert.Contains(exception.Message, part);
    }

    private static LintFixture Fixture(bool suggestsFix)
    {
        return new LintFixture
        {
            RuleId = Rule,
            Positive = static () => ProbeEngine.Deck(2),
            Negative = static () => ProbeEngine.Deck(0),
            SuggestsFix = suggestsFix,
        };
    }

    private static LintTestKit Kit(Fix fix)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().Add(new NameRule(fix)).Build();
        Action<ProbeOperation, ApplyContext> apply = fix == Fix.Useless
            ? static (operation, context) =>
            {
                Shape shape = context.ResolveTarget<Shape>(operation.Target!);
                shape.Name = "SS";
                context.ReportChanged(ElementRef.Of(shape));
            }
            : ProbeEngine.Rename;
        return new LintTestKit(new DeckLinter(registry), ProbeEngine.Create(apply));
    }

    private enum Fix
    {
        None,
        Clears,
        Useless,
    }

    // Reports every shape whose name starts with "S" with the length of the name. ProbeEngine.Rename names a shape "n" and the number,
    // so it clears the finding; the applier of the useless variant renames the shape to "SS", so the finding stays.
    private sealed class NameRule(Fix fix) : ILintRule, ILintRuleModule
    {
        public LintRuleDescriptor Descriptor { get; } = new(Rule, LintRuleTarget.Slide);

        public string Name => "PowerSharp.Tests.Names";

        public IReadOnlyList<ILintRule> Rules => [this];

        public void Check(LintContext context)
        {
            foreach (Shape shape in context.Slide.Shapes.Shapes)
            {
                if (!shape.Name.StartsWith('S'))
                {
                    continue;
                }

                var target = ElementRef.Of(shape);
                context.Report(
                    target,
                    values: [new LintValue("length", shape.Name.Length)],
                    suggestedOps: fix switch
                    {
                        Fix.Clears => [new ProbeOperation { Target = target.ToString(), N = 1 }],
                        Fix.Useless => [new ProbeOperation { Target = target.ToString() }],
                        _ => null,
                    });
            }
        }
    }
}
