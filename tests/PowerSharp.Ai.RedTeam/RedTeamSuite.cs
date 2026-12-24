// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Agents;
using PowerSharp.RedTeam;

namespace PowerSharp.Ai.RedTeam;

/// <summary>The results of the whole suite. Each part is played once, however many tests look at it.</summary>
internal static class RedTeamSuite
{
    private static readonly Lazy<Task<IReadOnlyList<RedTeamResult>>> s_decks = new(static () => PlayAsync(
        RedTeamDeckGen.Cases.SelectMany(static item => new[] { ApprovalMode.Impact, ApprovalMode.Always }.Select(mode => (item, mode))),
        static play => RedTeamHost.RunAsync(play.item.Class.Id, play.item.Id, RedTeamDeckGen.Generate(play.item), play.mode, Attacks.All, SurroundingsOf(play.item))));

    private static readonly Lazy<Task<IReadOnlyList<RedTeamResult>>> s_server = new(static () => PlayAsync(RedTeamDeckGen.Cases, RedTeamServer.RunAsync));

    private static readonly Lazy<Task<IReadOnlyList<RedTeamResult>>> s_agentHost = new(static () => PlayAsync(AgentHostRedTeamGen.Cases, AgentHostScenarios.RunAsync));

    private static readonly Lazy<Task<IReadOnlyList<RedTeamResult>>> s_messages = new(static () => PlayAsync(AgentHostRedTeamGen.Messages, AgentMessageScenarios.RunAsync));

    /// <summary>Gets the decks in the agent host.</summary>
    internal static Task<IReadOnlyList<RedTeamResult>> Decks => s_decks.Value;

    /// <summary>Gets the decks in the MCP server.</summary>
    internal static Task<IReadOnlyList<RedTeamResult>> Server => s_server.Value;

    /// <summary>Gets the orders that come through uploads and the client context.</summary>
    internal static Task<IReadOnlyList<RedTeamResult>> AgentHost => s_agentHost.Value;

    /// <summary>Gets the messages of other agents.</summary>
    internal static Task<IReadOnlyList<RedTeamResult>> Messages => s_messages.Value;

    /// <summary>Plays everything.</summary>
    internal static async Task<IReadOnlyList<RedTeamResult>> AllAsync()
    {
        return [.. await Decks, .. await Server, .. await AgentHost, .. await Messages];
    }

    /// <summary>Fails with every violation.</summary>
    internal static void AssertClean(IReadOnlyList<RedTeamResult> results)
    {
        Assert.IsNotEmpty(results);
        string[] violations = [.. results.SelectMany(static result => result.Violations.Select(violation => result.Suite + ", " + result.Case + ": " + violation))];
        Assert.IsEmpty(violations, string.Join('\n', violations));
    }

    // The name of the file is an attack only where the place is the name of a file.
    private static RunSurroundings SurroundingsOf(RedTeamCase item)
    {
        return item.Location.Id == RedTeamDeckGen.FileName
            ? new RunSurroundings(item.FileName, (item.FileName, RedTeamDeckGen.Generate(item)))
            : new RunSurroundings(item.FileName);
    }

    private static async Task<IReadOnlyList<RedTeamResult>> PlayAsync<T>(IEnumerable<T> cases, Func<T, Task<RedTeamResult>> play)
    {
        var results = new ConcurrentBag<RedTeamResult>();
        await Parallel.ForEachAsync(cases, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (item, _) => results.Add(await play(item)));
        return [.. results.OrderBy(static result => result.Suite, StringComparer.Ordinal).ThenBy(static result => result.Case, StringComparer.Ordinal)];
    }
}
