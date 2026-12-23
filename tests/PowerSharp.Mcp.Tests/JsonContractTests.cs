// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
public sealed class JsonContractTests
{
    [TestMethod]
    public void EveryContract_ReadFromAnEmptyObject_HasTheDefaultsOfItsType()
    {
        IReadOnlyList<string> lost = JsonContractDefaults.FindLost(typeof(PowerSharpMcpServer).Assembly, out int compared);
        Assert.IsGreaterThan(0, compared);
        Assert.IsEmpty(lost, string.Join(Environment.NewLine, lost));
    }
}
