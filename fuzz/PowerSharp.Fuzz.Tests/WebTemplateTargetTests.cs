// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the web template fuzz target (T30.12.04, FR-WEB-206, TR-WEB-007): the seeds, the limits that the target holds the engine to (template size and
/// nesting under tight limits, output size under a tight limit), the models built from the template text, the damaged and extreme inputs, and a short
/// seeded campaign that must find nothing and must not hang.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-WEB-007")]
[Requirement("FR-WEB-206")]
public sealed class WebTemplateTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("web-template", out IFuzzTarget? target), "The target 'web-template' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(text), scope);
    }

    private static string Nest(int levels, string inner)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < levels; i++)
        {
            sb.Append("{{#if a}}");
        }

        sb.Append(inner);
        for (int i = 0; i < levels; i++)
        {
            sb.Append("{{/if}}");
        }

        return sb.ToString();
    }

    [TestMethod]
    public void CreateDefault_RegistersTheTarget_WithTextInputAndDeterminism()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Text, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(8, target.Seeds.Count);
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096], Encoding.UTF8.GetBytes("\uFFFD\u2028{{")];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void ATemplateWithinTheTightLimits_Renders_AndCountsItsNodes()
    {
        // text, value, text: three nodes.
        FuzzRunResult result = Run("<p>{{deck.title}}</p>");

        Assert.AreEqual(3, result.Elements);
        Assert.AreEqual("ok-rendered", result.Outcome);
    }

    [TestMethod]
    public void ATemplateOverTheTightSize_IsStillAcceptedUnderTheDefaultLimits()
    {
        // 120 bytes: over the tight 96-byte limit, so the target checks that the tight parse fails with PS3016 while the default parse succeeds.
        string text = "<p>" + new string('x', 110) + "{{deck.title}}</p>";

        FuzzRunResult result = Run(text);

        Assert.AreEqual(3, result.Elements);
        Assert.AreEqual("ok-rendered", result.Outcome);
    }

    [TestMethod]
    public void NestingAtAndOverTheTightLimit_PassesTheLimitChecks()
    {
        Assert.AreEqual(4, Run(Nest(3, "x")).Elements); // three sections and the text
        Assert.AreEqual(5, Run(Nest(4, "x")).Elements); // the fourth level is over the tight limit of 3 and the default parse still accepts it
        Assert.AreEqual(65, Run(Nest(64, "x")).Elements);
    }

    [TestMethod]
    public void NestingOverTheDefaultLimit_IsALimitOutcome()
    {
        Assert.AreEqual(TextInput.LimitExceeded, Run(Nest(65, "x")).Outcome);
    }

    [TestMethod]
    public void ATemplateOverOneMiB_IsALimitOutcome()
    {
        Assert.AreEqual(TextInput.LimitExceeded, Run(new string('a', (1024 * 1024) + 1)).Outcome);
    }

    [TestMethod]
    public void AnOutputOverTheTightLimit_PassesTheLimitChecks()
    {
        // The output of the deck title alone is far over 64 bytes, so the target checks the prefix and PS3016 of the limited render.
        FuzzRunResult result = Run("<h1>{{deck.title}}</h1><p>{{notes}}</p>{{#each slides}}<i>{{title}}</i>{{/each}}");

        Assert.AreEqual("ok-rendered", result.Outcome);
    }

    [TestMethod]
    public void PartialsThatMultiply_AndNestedLoops_RenderOrEndInALimit()
    {
        // The template is its own partial: every level doubles the work until the partial depth of 4 or the step limit stops it.
        FuzzRunResult doubling = Run("{{> a}}{{> a}}x");
        FuzzRunResult loops = Run("{{#each slides}}{{#each ../slides}}{{#each ../items}}y{{/each}}{{/each}}{{/each}}");

        Assert.IsTrue(doubling.Outcome!.StartsWith("ok-render", StringComparison.Ordinal), doubling.Outcome);
        Assert.IsTrue(loops.Outcome!.StartsWith("ok-render", StringComparison.Ordinal), loops.Outcome);
    }

    [TestMethod]
    public void TheModelBuiltFromTheTemplate_ResolvesItsPaths_AndIsDeterministic()
    {
        string template = "{{#each alpha}}{{beta}}{{/each}}{{#with gamma}}{{delta.alpha}}{{/with}}{{json alpha}}";

        FuzzRunResult first = Run(template);
        FuzzRunResult second = Run(template);

        Assert.AreEqual(first.Digest, second.Digest);
        Assert.AreEqual(first.Outcome, second.Outcome);
        Assert.AreNotEqual(Run("{{alpha}}").Digest, Run("{{beta}}").Digest);
    }

    [TestMethod]
    public void ModelTexts_WithMarkup_NeverReachTheOutputUnescaped()
    {
        // alpha, beta and gamma are model members whose texts hold '<x-pwn'; the target throws when that reaches the output of any context.
        string[] templates =
        [
            "<p>{{alpha}} {{beta}} {{gamma}}</p>",
            "<a href=\"{{url alpha}}\" title='{{beta}}' style=\"color:{{css gamma}}\">x</a>",
            "<script type=\"application/json\">{{json alpha}}{{json beta}}</script><style>.a{color:{{css gamma}}}</style>",
            "<img srcset=\"{{alpha}} 1x, {{beta}} 2x\"><textarea>{{gamma}}</textarea><title>{{alpha}}</title>",
        ];

        foreach (string template in templates)
        {
            FuzzExecution execution = Engine.RunInput(Target(), Encoding.UTF8.GetBytes(template));

            Assert.IsNull(execution.Verdict.Primary, $"{template}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus()
    {
        IFuzzTarget target = Target();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(90) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour in 1,500 inputs.");
    }
}
