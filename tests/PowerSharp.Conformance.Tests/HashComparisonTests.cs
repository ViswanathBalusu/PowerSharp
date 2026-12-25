// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tools.Determinism;

namespace PowerSharp.Conformance.Tests;

/// <summary>The cross-RID comparison (T36.16.03; FR-TST-280) with made-up hashes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-280")]
public sealed class HashComparisonTests
{
    private static readonly string[] s_rids = ["linux-x64", "win-x64"];
    private static readonly string[] s_threeRids = ["linux-x64", "win-x64", "osx-arm64"];
    private static readonly string[] s_difference = ["subject 'save', input 'deck': linux-x64 and win-x64 differ (BB and AA)"];
    private static readonly string[] s_missing = ["no hashes of osx-arm64", "the hashes of linux-x64 are empty", "subject 'save', input 'deck': linux-x64 has no hash"];

    [TestMethod]
    public void Compare_TheSameHashes_ReportsNothing()
    {
        var hashes = new Dictionary<string, IReadOnlyList<string>> { ["win-x64"] = ["save\tdeck\tAA"], ["linux-x64"] = ["save\tdeck\tAA", ""] };

        Assert.IsEmpty(HashComparison.Compare(hashes, s_rids));
    }

    [TestMethod]
    public void Compare_ADifference_NamesTheSubjectAndTheRidPair()
    {
        var hashes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["win-x64"] = ["save\tdeck\tAA", "pdf\tdeck\tCC"],
            ["linux-x64"] = ["save\tdeck\tBB", "pdf\tdeck\tCC"],
        };

        List<string> failures = HashComparison.Compare(hashes, s_rids);

        CollectionAssert.AreEqual(s_difference, failures);
    }

    [TestMethod]
    public void Compare_ADifferentPackage_NamesTheFirstPartInTheOrderOfThePackage()
    {
        var hashes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["win-x64"] = ["save\tdeck\tAA", "save > b.xml\tdeck\t01", "save > z.xml\tdeck\t02", "save > a.xml\tdeck\t03"],
            ["linux-x64"] = ["save\tdeck\tBB", "save > b.xml\tdeck\t01", "save > z.xml\tdeck\t04", "save > only.xml\tdeck\t05", "save > a.xml\tdeck\t03"],
        };

        List<string> failures = HashComparison.Compare(hashes, s_rids);

        CollectionAssert.AreEqual(new[] { s_difference[0] + "; the first part that differs is 'z.xml' (2 of 4 parts)" }, failures);
        Assert.AreEqual("1 difference(s) in: save", HashComparison.Summarize(failures));
    }

    [TestMethod]
    public void Compare_ADifferentPackageWithTheSameParts_SaysSo()
    {
        var hashes = new Dictionary<string, IReadOnlyList<string>> { ["win-x64"] = ["save\tdeck\tAA", "save > b.xml\tdeck\t01"], ["linux-x64"] = ["save\tdeck\tBB", "save > b.xml\tdeck\t01"] };

        List<string> failures = HashComparison.Compare(hashes, s_rids);

        CollectionAssert.AreEqual(new[] { s_difference[0] + "; the parts are the same, their order or their compression is not" }, failures);
    }

    [TestMethod]
    public void Compare_WhatIsMissing_IsAFailure()
    {
        var hashes = new Dictionary<string, IReadOnlyList<string>> { ["win-x64"] = ["save\tdeck\tAA"], ["linux-x64"] = [] };

        List<string> failures = HashComparison.Compare(hashes, s_threeRids);

        CollectionAssert.AreEqual(s_missing, failures);
    }
}
