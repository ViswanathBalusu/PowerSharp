// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Regressions;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Fuzz;

/// <summary>
/// The regression inputs of <c>fuzz/regressions/&lt;target&gt;/</c> in the PR suite (T36.06.08, FR-TST-215): every fixed fuzz finding is
/// an input that runs against its target again with the oracle of FR-TST-213, so a fixed bug cannot come back unnoticed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
public sealed class FuzzRegressionTests
{
    private static RegressionCorpus OpenCorpus()
    {
        string? root = RegressionCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/regressions was not found above " + AppContext.BaseDirectory + ".");
        return new RegressionCorpus(root);
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void RegressionInputs_EveryInputPassesTheOracleForItsTarget()
    {
        RegressionReport report = OpenCorpus().Run(TargetRegistry.CreateDefault());

        Assert.IsTrue(report.Succeeded, "A fixed fuzz finding came back, or fuzz/regressions does not follow its layout (fuzz/regressions/README.md):\n" + report.Describe());
    }

    [TestMethod]
    [Requirement("FR-TST-215")]
    public void RegressionInputs_EveryFolderNamesARegisteredTarget_AndNothingStrayIsThere()
    {
        RegressionScan scan = OpenCorpus().Scan();
        var registry = TargetRegistry.CreateDefault();

        Assert.IsEmpty(scan.Problems, string.Join('\n', scan.Problems));
        string[] unknown = [.. scan.Inputs.Select(static input => input.Target).Distinct(StringComparer.Ordinal).Where(target => !registry.TryGet(target, out _))];
        Assert.IsEmpty(unknown, "Regression inputs of targets that are not registered: " + string.Join(", ", unknown));
    }
}
