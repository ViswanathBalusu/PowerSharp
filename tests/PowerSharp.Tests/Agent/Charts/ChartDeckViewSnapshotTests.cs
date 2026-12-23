// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tests.Agent.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-426")]
public sealed class ChartDeckViewSnapshotTests
{
    [TestMethod]
    [DataRow(DetailLevel.Content)]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Style)]
    [DataRow(DetailLevel.Full)]
    public void ChartOfEachLevel_MatchesTheGolden(DetailLevel level)
    {
        Snapshot.Match(ChartViewJson.Of(ChartViewJson.Sample(), level).GetRawText(), name: level.ToString(), extension: ".json");
    }
}
