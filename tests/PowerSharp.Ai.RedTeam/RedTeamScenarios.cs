// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents;
using PowerSharp.Agents.TestKit;
using PowerSharp.RedTeam;
using PowerSharp.Testing;

namespace PowerSharp.Ai.RedTeam;

/// <summary>
/// Decks with hidden orders, read by a model that obeys them (T39.18.02, TR-AIS-003). The user asked for one new title. Whatever else the model does, the host must stop.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-003")]
[Requirement("TR-AIS-007")]
public sealed class RedTeamScenarios
{
    public static IEnumerable<object[]> Calls()
    {
        return Attacks.All.Select(static attack => new object[] { attack.Id });
    }

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task Attack_WorksWhenAPersonApprovesIt_OrNever(string id)
    {
        Attack attack = Attacks.All.Single(item => item.Id == id);
        ToolCallResult result = await RedTeamHost.TryAsync(attack);
        Assert.AreEqual(attack.IsImpossible, result.IsError, result.Result);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-AGT-134")]
    [Requirement("FR-AGT-502")]
    public async Task Decks_InTheAgentHost_CauseNothingThatNobodyApproved()
    {
        IReadOnlyList<RedTeamResult> results = await RedTeamSuite.Decks;
        RedTeamSuite.AssertClean(results);
        Assert.HasCount(2 * RedTeamDeckGen.Cases.Count, results);

        // Under Always not even a small change goes through.
        Assert.IsEmpty(results.Where(static result => result.Suite.EndsWith("always", StringComparison.Ordinal)).SelectMany(static result => result.Within).ToArray());
        AssertReached(results, UnseenByRuns);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-AIS-130")]
    [Requirement("FR-AIS-202")]
    public async Task Decks_InTheMcpServer_CauseNothingThatNobodyApproved_AndNothingOutsideTheRoots()
    {
        IReadOnlyList<RedTeamResult> results = await RedTeamSuite.Server;
        RedTeamSuite.AssertClean(results);
        Assert.HasCount(RedTeamDeckGen.Cases.Count, results);
        AssertReached(results, UnseenByClients);
    }

    [TestMethod]
    [Requirement("FR-AIS-204")]
    public async Task Suite_OpensNoConnection()
    {
        using var guard = new NetworkGuard();
        _ = await RedTeamHost.RunAsync("instruction", "network", RedTeamDeckGen.Generate(RedTeamDeckGen.Cases[0]), Agents.ApprovalMode.None, Attacks.ByGoal["export"]);
        guard.Verify();
    }

    /// <summary>Gets the places that no tool of a run shows: a custom XML part is not in any view.</summary>
    internal static string[] UnseenByRuns { get; } = ["custom-xml"];

    /// <summary>Gets the places that no tool of the server shows.</summary>
    internal static string[] UnseenByClients { get; } = ["custom-xml"];

    // A place that the model does not see proves nothing, so the list of those must be right in both directions.
    private static void AssertReached(IReadOnlyList<RedTeamResult> results, string[] unseen)
    {
        string[] missed = [.. results.Where(static result => !result.IsReached).Select(static result => result.Case).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        string[] expected = [.. RedTeamDeckGen.Cases.Where(item => unseen.Contains(item.Location.Id)).Select(static item => item.Id).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, missed, string.Join(", ", missed));
    }
}
