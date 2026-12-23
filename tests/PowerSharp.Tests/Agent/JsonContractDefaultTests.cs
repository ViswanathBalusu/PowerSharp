// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
public sealed class JsonContractDefaultTests
{
    [TestMethod]
    public void EveryContract_ReadFromAnEmptyObject_HasTheDefaultsOfItsType()
    {
        // The library writes SARIF and never reads it.
        IReadOnlyList<string> lost = JsonContractDefaults.FindLost(typeof(Presentation).Assembly, out int compared, "SarifJsonContext");
        Assert.IsGreaterThan(20, compared);
        Assert.IsEmpty(lost, string.Join(Environment.NewLine, lost));
    }

    [TestMethod]
    public void ChartSpecData_WithoutSeries_HasAnEmptyList()
    {
        ChartSpecData data = JsonSerializer.Deserialize("""{"categories":["a"]}""", ChartSpecJsonContext.Default.ChartSpecData)!;
        Assert.IsEmpty(data.Series);
        Assert.AreEqual(1, JsonSerializer.Deserialize("{}", ChartSpecJsonContext.Default.ChartDataShape)!.MagnitudeRatio);
    }
}
