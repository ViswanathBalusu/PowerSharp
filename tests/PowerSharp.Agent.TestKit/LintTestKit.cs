// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// The fixtures of one lint rule (TR-AIX-004): a deck the rule reports and a deck it does not. The builders are called several times and
/// must build the same deck each time, with the same IDs.
/// </summary>
public sealed record LintFixture
{
    /// <summary>Gets the code of the rule, for example <c>PSL3801</c>.</summary>
    public required string RuleId { get; init; }

    /// <summary>Gets the builder of a deck with at least one finding of the rule.</summary>
    public required Func<Presentation> Positive { get; init; }

    /// <summary>Gets the builder of a deck with no finding of the rule.</summary>
    public required Func<Presentation> Negative { get; init; }

    /// <summary>Gets the options of the lint runs, for example other thresholds; <see langword="null"/> for the defaults.</summary>
    public LintOptions? Options { get; init; }

    /// <summary>
    /// Gets a value indicating whether the findings of the rule carry suggested operations. When <see langword="true"/>, every finding
    /// must carry them and they are applied; when <see langword="false"/>, no finding may carry any, so no fix goes unverified.
    /// </summary>
    public bool SuggestsFix { get; init; }

    /// <summary>
    /// Gets how far a finding is from being cleared, smaller being better, for example the points a font is too small. With it, a fix that
    /// leaves the finding but lowers this number counts as a reduction; without it, only fewer findings do.
    /// </summary>
    public Func<LintFinding, double>? Measure { get; init; }
}

/// <summary>
/// The lint fixture harness (T38.04.08, FR-AIX-163, TR-AIX-004): area test projects declare a <see cref="LintFixture"/> per rule, and
/// <see cref="Verify"/> checks that the positive deck is reported, that the negative deck is not, and that the suggested operations of
/// every finding clear it or reduce it.
/// </summary>
/// <remarks>
/// Only the rule of the fixture runs. A run that could not check the rule (not registered, failed, no layout, findings left out) is a
/// failure, so a negative fixture never passes because nothing ran.
/// </remarks>
public sealed class LintTestKit
{
    /// <summary>Creates a kit over a linter and the engine that applies the suggested operations.</summary>
    /// <param name="linter">The linter with the rules under test.</param>
    /// <param name="engine">The engine with the operations the rules suggest.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public LintTestKit(DeckLinter linter, OperationEngine engine)
    {
        ArgumentNullException.ThrowIfNull(linter);
        ArgumentNullException.ThrowIfNull(engine);
        Linter = linter;
        Engine = engine;
    }

    /// <summary>Gets the linter.</summary>
    public DeckLinter Linter { get; }

    /// <summary>Gets the engine that applies suggested operations.</summary>
    public OperationEngine Engine { get; }

    /// <summary>Creates a kit over the rules of the core package and the given rule modules, and the core operations.</summary>
    /// <param name="modules">The modules of the area under test, not the core ones.</param>
    /// <returns>The kit.</returns>
    public static LintTestKit For(params ILintRuleModule[] modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        LintRuleRegistryBuilder builder = new LintRuleRegistryBuilder().AddCore();
        foreach (ILintRuleModule module in modules)
        {
            _ = builder.Add(module);
        }

        return new LintTestKit(new DeckLinter(builder.Build()), new OperationEngine(OperationRegistry.Core));
    }

    /// <summary>Checks a rule against its fixtures.</summary>
    /// <param name="fixture">The fixtures.</param>
    public void Verify(LintFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        using (Presentation negative = fixture.Negative())
        {
            LintFinding[] unexpected = Findings(negative, fixture);
            if (unexpected.Length > 0)
            {
                Assert.Fail("The negative fixture of " + fixture.RuleId + " has findings:\n" + Lines(unexpected));
            }
        }

        int count;
        using (Presentation positive = fixture.Positive())
        {
            LintFinding[] findings = Findings(positive, fixture);
            count = findings.Length;
            if (count == 0)
            {
                Assert.Fail("The positive fixture of " + fixture.RuleId + " has no finding.");
            }

            foreach (LintFinding finding in findings)
            {
                if ((finding.SuggestedOps.Count > 0) != fixture.SuggestsFix)
                {
                    Assert.Fail(fixture.SuggestsFix
                        ? "A finding of " + fixture.RuleId + " has no suggested operations: " + finding
                        : "A finding of " + fixture.RuleId + " has suggested operations; set SuggestsFix so that they are verified: " + finding);
                }
            }
        }

        for (int i = 0; fixture.SuggestsFix && i < count; i++)
        {
            VerifyFix(fixture, i);
        }
    }

    // Applies the suggestions of one finding to a fresh deck, as an agent does with the report it got.
    private void VerifyFix(LintFixture fixture, int index)
    {
        using Presentation deck = fixture.Positive();
        LintFinding[] before = Findings(deck, fixture);
        if (index >= before.Length)
        {
            Assert.Fail("The positive fixture of " + fixture.RuleId + " does not give the same findings each time it is built.");
        }

        LintFinding finding = before[index];
        ApplyResult result = Engine.Apply(deck, finding.SuggestedOps, new ApplyOptions(Lint: false));
        if (!result.Succeeded)
        {
            Assert.Fail("The suggested operations of " + finding + " do not apply:\n" + string.Join('\n', result.Errors));
        }

        LintFinding[] after = Findings(deck, fixture);
        LintFinding[] was = At(before, finding);
        LintFinding[] left = At(after, finding);
        bool cleared = left.Length == 0;
        bool fewer = left.Length < was.Length;
        bool closer = fixture.Measure is { } measure && left.Length == was.Length && left.Sum(measure) < was.Sum(measure);
        if (after.Length > before.Length || !(cleared || fewer || closer))
        {
            Assert.Fail(
                "The suggested operations of " + finding + " neither clear nor reduce it (" + before.Length.ToString(CultureInfo.InvariantCulture)
                + " findings before, " + after.Length.ToString(CultureInfo.InvariantCulture) + " after):\n" + Lines(after));
        }
    }

    private static LintFinding[] At(LintFinding[] findings, LintFinding target)
    {
        return [.. findings.Where(finding => finding.Ref.ToString() == target.Ref.ToString())];
    }

    private static string Lines(LintFinding[] findings)
    {
        return string.Join('\n', findings.Select(static finding => finding.ToString()));
    }

    private LintFinding[] Findings(Presentation presentation, LintFixture fixture)
    {
        LintOptions options = fixture.Options ?? LintOptions.Default;
        LintRuleSettings settings = options.Rules.TryGetValue(fixture.RuleId, out LintRuleSettings? given) ? given : new LintRuleSettings();
        options = options.WithRule(fixture.RuleId, settings with { Enabled = true }) with { OnlyEnabledRules = true };
        LintReport report = Linter.Lint(presentation, options);
        if (report.Notes.Count > 0)
        {
            Assert.Fail("The rule " + fixture.RuleId + " was not checked completely:\n" + string.Join('\n', report.Notes));
        }

        return [.. report.Findings.Where(finding => finding.RuleId == fixture.RuleId)];
    }
}
