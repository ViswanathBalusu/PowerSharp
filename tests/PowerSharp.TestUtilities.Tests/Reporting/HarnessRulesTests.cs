// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Testing.Tests.Reporting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TST-005")]
public sealed class HarnessRulesTests
{
    private static readonly Regex s_ruleId = new("^PSH-[A-Z]{2}-[0-9]{3}$", RegexOptions.CultureInvariant);
    private static readonly Regex s_requirement = new("^FR-TST-[0-9]{3}$", RegexOptions.CultureInvariant);
    private static readonly Regex s_pascalCase = new("^[A-Z][A-Za-z0-9]+$", RegexOptions.CultureInvariant);

    public static IEnumerable<(string Harness, IReadOnlyList<HarnessRule> Rules)> Tables()
    {
        yield return (HarnessRules.RoundTripHarness, HarnessRules.RoundTrip);
        yield return (HarnessRules.SchemaHarness, HarnessRules.Schema);
        yield return (HarnessRules.VisualHarness, HarnessRules.Visual);
        yield return (HarnessRules.FuzzHarness, HarnessRules.Fuzz);
        yield return (HarnessRules.VeraPdfHarness, HarnessRules.VeraPdf);
        yield return (HarnessRules.ParityHarness, HarnessRules.Parity);
        yield return (HarnessRules.DeterminismHarness, HarnessRules.Determinism);
    }

    public static string TableName(System.Reflection.MethodInfo method, object[] data)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{method.Name} ({data[0]})");
    }

    [TestMethod]
    [DynamicData(nameof(Tables), DynamicDataDisplayName = nameof(TableName))]
    public void Table_Rules_HaveWellFormedUniqueSortedIdsAndMetadata(string harness, IReadOnlyList<HarnessRule> rules)
    {
        Assert.IsNotEmpty(rules);
        string[] ids = [.. rules.Select(static r => r.Id)];
        CollectionAssert.AreEqual(ids.Order(StringComparer.Ordinal).ToArray(), ids, "Declared in ID order.");
        Assert.HasCount(ids.Length, ids.Distinct(StringComparer.Ordinal));
        foreach (HarnessRule rule in rules)
        {
            Assert.IsTrue(s_ruleId.IsMatch(rule.Id), rule.Id);
            Assert.IsTrue(s_pascalCase.IsMatch(rule.Name), rule.Name);
            Assert.IsTrue(s_requirement.IsMatch(rule.Requirement), rule.Requirement);
            Assert.IsFalse(string.IsNullOrWhiteSpace(rule.ShortDescription), rule.Id);
            Assert.IsTrue(rule.ShortDescription.EndsWith('.'), rule.Id + ": a description is a sentence.");
            Assert.AreNotEqual(SarifLevel.None, rule.DefaultLevel, rule.Id);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Tables), DynamicDataDisplayName = nameof(TableName))]
    public void Create_Harness_BuildsARunWithTheWholeTable(string harness, IReadOnlyList<HarnessRule> rules)
    {
        SarifRun run = HarnessRules.Create(harness, "1.2.3")
            .WithInvocation(new HarnessInvocation("subset", new Dictionary<string, string>()))
            .Build();

        Assert.AreEqual(harness, run.Tool.Driver.Name);
        Assert.AreEqual("1.2.3", run.Tool.Driver.Version);
        CollectionAssert.AreEqual(
            rules.Select(static r => r.Id).ToArray(),
            run.Tool.Driver.Rules.Select(static r => r.Id).ToArray());
    }

    [TestMethod]
    public void Tables_AllHarnesses_ShareNoRuleId()
    {
        string[] ids = [.. Tables().SelectMany(static t => t.Rules).Select(static r => r.Id)];

        Assert.HasCount(ids.Length, ids.Distinct(StringComparer.Ordinal));
    }

    [TestMethod]
    public void Tables_PrefixOfTheId_IdentifiesTheHarness()
    {
        foreach ((string harness, IReadOnlyList<HarnessRule> rules) in Tables())
        {
            string prefix = rules[0].Id.Substring(0, 7);
            Assert.IsTrue(rules.All(r => r.Id.StartsWith(prefix, StringComparison.Ordinal)), harness);
        }
    }

    [TestMethod]
    public void Create_UnknownHarness_Throws()
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(() => HarnessRules.Create("nope"));

        StringAssert.Contains(ex.Message, "nope");
    }

    [TestMethod]
    public void ToDescriptor_Rule_CarriesIdNameDescriptionLevelAndRequirement()
    {
        HarnessRule rule = new("PSH-ZZ-001", "Example", "Something is wrong.", SarifLevel.Warning, "FR-TST-999");

        SarifReportingDescriptor descriptor = rule.ToDescriptor();

        Assert.AreEqual("PSH-ZZ-001", descriptor.Id);
        Assert.AreEqual("Example", descriptor.Name);
        Assert.AreEqual("Something is wrong.", descriptor.ShortDescription!.Text);
        Assert.AreEqual(SarifLevel.Warning, descriptor.DefaultConfiguration!.Level);
        Assert.AreEqual("FR-TST-999", (string?)descriptor.Properties!["requirement"]);
    }
}
