// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.Agent.Tests.Drivers;

/// <summary>
/// The driver of the tool level (T36.09.03, FR-TST-411, FR-TST-412): a scripted model gets the goal and the tools of <see cref="PowerSharpTools"/>, and the function-calling loop of the test kit runs
/// what it asks for.
/// </summary>
internal sealed class ToolLevelDriver : IAgentLevelDriver
{
    public AgentScenarioLevel Level => AgentScenarioLevel.Tool;

    public Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck)
    {
        return RunAsync(scenario, corpusDeck, async (session, defects) =>
        {
            using ScriptedChatClient model = scenario.Turns!.CreateClient();
            await ConverseAsync(scenario, model, CreateTools(session, defects)).ConfigureAwait(false);
        });
    }

    /// <summary>Runs a conversation on the deck of a scenario.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="corpusDeck">The file that it starts with, or <see langword="null"/> when <c>start</c> makes one.</param>
    /// <param name="converse">Has the conversation with the tools of a session. What a tool did not expect goes into the list.</param>
    /// <returns>The deck that was changed last.</returns>
    internal static async Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck, Func<PresentationSession, ICollection<string>, Task> converse)
    {
        // The deck begins as it does at the operation level, with the same clock and the same IDs.
        using var start = new ScenarioRun();
        OperationLevelDriver.Begin(start, scenario, corpusDeck);

        using var session = new PresentationSession(new PresentationSessionOptions { Layout = ScenarioFonts.Layout, Resources = ScenarioImages.Resolver });
        DeckHandle deck = session.Add(start.Deck, "deck", leaveOpen: true);

        // A model that builds a deck from an outline gets a new one: the result is the deck that was changed last.
        using IDisposable watch = session.Subscribe(commit => deck = commit.Kind == SessionCommitKind.Close ? deck : commit.Deck);
        var defects = new List<string>();
        await converse(session, defects).ConfigureAwait(false);
        if (defects.Count > 0)
        {
            throw new AgentStepException(string.Join('\n', defects));
        }

        return new AgentLevelRun(await session.ReadAsync(deck, ScenarioDecks.Save).ConfigureAwait(false));
    }

    /// <summary>Makes the tools of a session, with those that report and convert, because an MCP server always has them.</summary>
    /// <param name="session">The session.</param>
    /// <param name="defects">Gets what a tool did not expect.</param>
    internal static IReadOnlyList<AIFunction> CreateTools(PresentationSession session, ICollection<string> defects)
    {
        return PowerSharpTools.Create(new ToolsetOptions
        {
            Session = session,
            IncludeReportTools = true,
            IncludeEnhancementTools = true,
            UnexpectedError = (exception, _) => defects.Add(exception.ToString()),
        });
    }

    /// <summary>Has the scripted model work on the goal of a scenario with some tools, until it asks for no further one.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="model">The model with the turns of the scenario.</param>
    /// <param name="tools">The tools.</param>
    internal static async Task ConverseAsync(AgentScenario scenario, ScriptedChatClient model, IReadOnlyList<AIFunction> tools)
    {
        FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(
            model, [new ChatMessage(ChatRole.User, scenario.Goal)], new ChatOptions { Tools = [.. tools] }, maxRequests: model.TurnCount + 1).ConfigureAwait(false);
        model.VerifyAllConsumed();

        // The loop answers such calls with an error, as a provider does; in a script they are mistakes.
        if (result.Invocations.FirstOrDefault(static invocation => !invocation.Succeeded) is { } failed)
        {
            throw new AgentStepException("The call " + failed.CallId + " of " + failed.Name + " failed: " + (failed.Exception?.Message ?? failed.ResultText));
        }
    }
}
