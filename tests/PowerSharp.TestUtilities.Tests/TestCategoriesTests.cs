// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-003")]
public sealed class TestCategoriesTests
{
    [TestMethod]
    public void All_Always_ListsExactlyTheConstantsOfTheClass()
    {
        string[] constants = [.. typeof(TestCategories)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static f => f.IsLiteral)
            .Select(static f => (string)f.GetRawConstantValue()!)];

        CollectionAssert.AreEquivalent(constants, TestCategories.All.ToArray());
        Assert.AreEqual(TestCategories.All.Count, TestCategories.All.Distinct().Count());
    }

    [TestMethod]
    public void All_Always_MatchesSpec36Section31()
    {
        string[] expected =
        [
            "Unit", "Integration", "RoundTrip", "Schema", "Visual", "Parity",
            "Determinism", "Fuzz", "External", "ReferenceRunner", "Agent", "Slow",
        ];

        CollectionAssert.AreEqual(expected, TestCategories.All.ToArray());
    }

    [TestMethod]
    public void AllTestClassesOfThisAssembly_Always_CarryAKnownCategory()
    {
        var unknown = new List<string>();
        foreach (Type type in typeof(TestCategoriesTests).Assembly.GetTypes().Where(static t => t.GetCustomAttribute<TestClassAttribute>() != null))
        {
            string[] categories = [.. type.GetCustomAttributes<TestCategoryAttribute>().SelectMany(static a => a.TestCategories)];
            if (categories.Length == 0 || categories.Any(static c => !TestCategories.All.Contains(c)))
            {
                unknown.Add(type.Name);
            }
        }

        CollectionAssert.AreEqual(Array.Empty<string>(), unknown, "test classes without a category of spec 36 section 3.1");
    }
}
