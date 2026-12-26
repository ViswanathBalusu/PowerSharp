// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// A short campaign of every registered target (FR-TST-218). The tests of one class run one after another, and all targets take minutes of one processor, so
/// the targets are divided among classes of the same tests, which run side by side.
/// </summary>
public abstract class DefaultTargetsCampaignTests
{
    private const int Groups = 4;
    private const int PartsOfAGroup = 2;

    private readonly int _group;

    private protected DefaultTargetsCampaignTests(int group)
    {
        _group = group;
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    [TestCategory(TestCategories.Unit)]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(PartsOfAGroup - 1)]
    public void DefaultTargets_ShortCampaign_FindsNothingAndGrowsTheCorpus(int row)
    {
        // All targets in one test take longer than a test may on a slow runner, so each part runs every eighth target. The classes and the rows have to be all parts.
        Type[] classes = [.. typeof(DefaultTargetsCampaignTests).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(DefaultTargetsCampaignTests)))];
        CollectionAssert.AreEquivalent(Enumerable.Range(0, Groups).ToArray(), classes.Select(static type => ((DefaultTargetsCampaignTests)Activator.CreateInstance(type)!)._group).ToArray());
        Assert.HasCount(PartsOfAGroup, typeof(DefaultTargetsCampaignTests).GetMethod(nameof(DefaultTargets_ShortCampaign_FindsNothingAndGrowsTheCorpus))!.GetCustomAttributes(typeof(DataRowAttribute), false));

        // A small, fixed-seed version of the smoke run: every target accepts the mutated inputs of 500 steps without a finding.
        int part = _group + (row * Groups);
        var engine = new Engine();
        List<string> failures = [];
        foreach (IFuzzTarget target in TargetRegistry.CreateDefault().Targets.Where((_, index) => index % (Groups * PartsOfAGroup) == part))
        {
            FuzzCampaignResult result = engine.Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 500, MaxDuration = TimeSpan.FromSeconds(60) });
            failures.AddRange(result.Findings.Select(finding => $"{target.Name}: {finding.Kind} {finding.Message}"));
            Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{target.Name} found no new behaviour in 500 inputs.");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }
}

/// <summary>The first quarter of the targets.</summary>
[TestClass]
public sealed class DefaultTargetsCampaign1Tests() : DefaultTargetsCampaignTests(0);

/// <summary>The second quarter of the targets.</summary>
[TestClass]
public sealed class DefaultTargetsCampaign2Tests() : DefaultTargetsCampaignTests(1);

/// <summary>The third quarter of the targets.</summary>
[TestClass]
public sealed class DefaultTargetsCampaign3Tests() : DefaultTargetsCampaignTests(2);

/// <summary>The last quarter of the targets.</summary>
[TestClass]
public sealed class DefaultTargetsCampaign4Tests() : DefaultTargetsCampaignTests(3);
