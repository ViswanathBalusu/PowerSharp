// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Testing.Tests.Reporting;

// Needs real culture data (de-DE with a decimal comma), so it only does its work in the InvariantGlobalizationOff
// configuration (FR-TST-008). It changes the current culture, so the class does not run in parallel.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-481")]
[DoNotParallelize]
public sealed class SarifLogCultureTests
{
    [TestMethod]
    public void ToJson_GermanCulture_WritesTheSameTextAsTheInvariantCulture()
    {
        TestGlobalization.RequireCultureData();
        HarnessFinding finding = new(
            "PSH-VI-001",
            "m",
            "id",
            Metrics: new Dictionary<string, double> { ["ssim"] = 0.9981, ["share"] = 1234.5 });
        string Build()
        {
            return SarifLog.Create(
                HarnessRules.Create(HarnessRules.VisualHarness)
                    .AddFinding(finding)
                    .WithInvocation(new HarnessInvocation("s", new Dictionary<string, string>(), StartTimeUtc: new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)))
                    .Build()).ToJson();
        }

        string invariant = Build();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.AreEqual(invariant, Build());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
