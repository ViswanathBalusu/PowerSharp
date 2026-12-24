// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Accessibility;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Accessibility;

/// <summary>Tests of the catalog of accessibility criteria (T40.27.01, FR-ENH-220).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-220")]
public sealed class CriterionCatalogTests
{
    [TestMethod]
    public void Catalog_EveryRuleIsAnActiveLintRule()
    {
        foreach (AccessibilityCriterion criterion in CriterionCatalog.All)
        {
            foreach (string rule in criterion.Rules)
            {
                Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(rule), out CodeInfo? info), criterion.Id + " " + rule);
                Assert.AreEqual(DiagnosticCodeKind.LintRule, info.Kind, rule);
                Assert.IsFalse(info.IsRetired, rule);
            }

            CollectionAssert.AreEqual(criterion.Rules.Order(StringComparer.Ordinal).Distinct().ToArray(), criterion.Rules.ToArray(), criterion.Id);
        }
    }

    [TestMethod]
    public void Catalog_EveryCriterionHasRulesOrIsManual()
    {
        Assert.IsNotEmpty(CriterionCatalog.All);
        foreach (AccessibilityCriterion criterion in CriterionCatalog.All)
        {
            Assert.AreNotEqual(criterion.IsManual, criterion.Rules.Count > 0, criterion.Id);
        }
    }

    [TestMethod]
    public void Catalog_IsInTheOrderOfTheStandardWithTheClauseOfTheSameNumber()
    {
        Assert.AreEqual("2.2", CriterionCatalog.WcagVersion);
        Assert.AreEqual("3.2.1", CriterionCatalog.En301549Version);
        Version[] ids = [.. CriterionCatalog.All.Select(static criterion => Version.Parse(criterion.Id))];
        CollectionAssert.AreEqual(ids.Order().ToArray(), ids);
        foreach (AccessibilityCriterion criterion in CriterionCatalog.All)
        {
            Assert.AreEqual("10." + criterion.Id, criterion.Clause);
            Assert.IsTrue(criterion.Level is "A" or "AA", criterion.Id);
            Assert.IsFalse(string.IsNullOrWhiteSpace(criterion.Name), criterion.Id);
        }
    }

    [TestMethod]
    [DataRow("1.1.1", "PSL3810")]
    [DataRow("1.2.2", "PSL1501")]
    [DataRow("1.3.1", "PSL3812")]
    [DataRow("1.3.2", "PSL3811")]
    [DataRow("1.4.3", "PSL3823")]
    [DataRow("1.4.11", "PSL1708")]
    [DataRow("2.3.1", "PSL2006")]
    [DataRow("2.4.2", "PSL3801")]
    [DataRow("2.4.4", "PSL3813")]
    [DataRow("3.1.2", "PSL3814")]
    public void Catalog_MapsTheCriterionToItsRule(string id, string rule)
    {
        Assert.Contains(rule, CriterionCatalog.All.Single(criterion => criterion.Id == id).Rules);
    }

    [TestMethod]
    [DataRow("""{"id":"1.1.1","name":"n","level":"A","clause":"10.1.1.1"}""")]
    [DataRow("""{"id":"1.1.1","name":"n","level":"A","clause":"10.1.1.1","rules":["PSL3810"],"manual":true}""")]
    [DataRow("""{"id":"1.1.1","name":"n","level":"A","clause":"10.1.1.1","manual":true},{"id":"1.1.1","name":"n","level":"A","clause":"10.1.1.1","manual":true}""")]
    public void Read_RejectsACriterionWithoutOneClearStatus(string criteria)
    {
        string json = """{"schemaVersion":1,"wcag":"2.2","en301549":"3.2.1","criteria":[""" + criteria + "]}";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => CriterionCatalog.Read(stream));
    }
}
