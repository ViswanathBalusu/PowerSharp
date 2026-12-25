// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.Agent.Tests.Drivers;

/// <summary>
/// The driver of the tool level (T36.09.03, FR-TST-411, FR-TST-412): a scripted model gets the goal and the tools of <see cref="PowerSharpTools"/>, and the function-calling loop of the test kit runs
/// what it asks for. When the scenario has a script for the operation level too, the two decks have to be the same, byte for byte.
/// </summary>
internal sealed class ToolLevelDriver : IAgentLevelDriver
{
    public AgentScenarioLevel Level => AgentScenarioLevel.Tool;

    public async Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck)
    {
        // The deck begins as it does at the operation level, with the same clock and the same IDs.
        using var start = new ScenarioRun();
        if (corpusDeck is not null)
        {
            start.Open(corpusDeck);
        }
        else if (start.Execute(new ScenarioStep(-1, ScenarioStepKind.Start, null, (JsonObject)scenario.Start.DeepClone(), [], [])) is { } failure)
        {
            throw new AgentStepException("The start failed: " + string.Join("; ", failure.Messages));
        }

        using var session = new PresentationSession(new PresentationSessionOptions { Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver });
        DeckHandle deck = session.Add(start.Deck, "deck", leaveOpen: true);

        // A model that builds a deck from an outline gets a new one: the result is the deck that was changed last.
        using IDisposable watch = session.Subscribe(commit => deck = commit.Kind == SessionCommitKind.Close ? deck : commit.Deck);
        var defects = new List<string>();
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(new ToolsetOptions { Session = session, UnexpectedError = (exception, _) => defects.Add(exception.ToString()) });
        await ConverseAsync(scenario, tools).ConfigureAwait(false);
        if (defects.Count > 0)
        {
            throw new AgentStepException(string.Join('\n', defects));
        }

        byte[] made = await session.ReadAsync(deck, ScenarioDecks.Save).ConfigureAwait(false);
        if (scenario.Operations is not null)
        {
            AgentLevelRun operations = await new OperationLevelDriver().RunAsync(scenario, corpusDeck).ConfigureAwait(false);
            if (Compare(operations.Deck, made) is { } difference)
            {
                throw new AgentStepException("The deck is not that of the operation level: " + difference);
            }
        }

        return new AgentLevelRun(made);
    }

    /// <summary>Says how two decks differ.</summary>
    /// <param name="expected">The one deck.</param>
    /// <param name="actual">The other deck.</param>
    /// <returns>The parts that differ, or <see langword="null"/> when the files are the same.</returns>
    internal static string? Compare(byte[] expected, byte[] actual)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return null;
        }

        Dictionary<string, byte[]> before = Parts(expected);
        Dictionary<string, byte[]> after = Parts(actual);
        string[] names = [.. before.Keys.Union(after.Keys).Where(name => !before.TryGetValue(name, out byte[]? one) || !after.TryGetValue(name, out byte[]? two) || !one.AsSpan().SequenceEqual(two)).Order(StringComparer.Ordinal)];
        return names.Length == 0 ? "the parts are the same, but the files are not." : string.Join(", ", names);
    }

    private static async Task ConverseAsync(AgentScenario scenario, IReadOnlyList<AIFunction> tools)
    {
        using ScriptedChatClient model = scenario.Turns!.CreateClient();
        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(
            model, [new ChatMessage(ChatRole.User, scenario.Goal)], new ChatOptions { Tools = [.. tools] }, maxRequests: model.TurnCount + 1).ConfigureAwait(false);
        model.VerifyAllConsumed();

        // The loop answers such calls with an error, as a provider does; in a script they are mistakes.
        if (result.Invocations.FirstOrDefault(static invocation => !invocation.Succeeded) is { } failed)
        {
            throw new AgentStepException("The call " + failed.CallId + " of " + failed.Name + " failed: " + (failed.Exception?.Message ?? failed.ResultText));
        }
    }

    private static Dictionary<string, byte[]> Parts(byte[] deck)
    {
        using var zip = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(static entry => entry.FullName, Read, StringComparer.Ordinal);

        static byte[] Read(ZipArchiveEntry entry)
        {
            using Stream part = entry.Open();
            using var bytes = new MemoryStream();
            part.CopyTo(bytes);
            return bytes.ToArray();
        }
    }
}
