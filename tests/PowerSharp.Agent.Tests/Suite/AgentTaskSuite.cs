// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.TestKit;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Agent.Tests.Suite;

/// <summary>How a scenario ended at a level.</summary>
internal enum AgentOutcome
{
    /// <summary>The script ran and every check holds.</summary>
    Passed,

    /// <summary>A step or a check failed.</summary>
    Failed,

    /// <summary>A request to the scripted model was not the one that the script expects, or a turn of it was not used.</summary>
    Diverged,

    /// <summary>An operation of the script no longer fits its schema (FR-TST-415).</summary>
    ScriptBroken,

    /// <summary>The suite has no driver for the level. It counts as a failure, so that a level cannot be left out unseen.</summary>
    NoDriver,

    /// <summary>The corpus file that the scenario starts with is not in the cache.</summary>
    Inconclusive,
}

/// <summary>What the script of a level left behind.</summary>
/// <param name="Deck">The saved deck.</param>
internal sealed record AgentLevelRun(byte[] Deck)
{
    /// <summary>Gets the result of every step, or <see langword="null"/> for a level without steps.</summary>
    internal IReadOnlyList<JsonNode?>? StepResults { get; init; }

    /// <summary>Gets the result of the last batch of the steps.</summary>
    internal JsonNode? LastBatch { get; init; }
}

/// <summary>Runs the script of one level. A step that fails throws an <see cref="AgentStepException"/>, and a scripted model that is asked something else a <see cref="ChatScriptException"/>.</summary>
internal interface IAgentLevelDriver
{
    /// <summary>Gets the level.</summary>
    AgentScenarioLevel Level { get; }

    /// <summary>Runs the script of a scenario.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="corpusDeck">The deck that it starts with, or <see langword="null"/> when <c>start</c> makes one.</param>
    Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck);
}

/// <summary>A step of a script that failed.</summary>
internal sealed class AgentStepException(string message, bool isScriptBroken = false) : Exception(message)
{
    /// <summary>Gets whether the operation does not fit its schema.</summary>
    internal bool IsScriptBroken { get; } = isScriptBroken;
}

/// <summary>The outcome of one scenario at one level.</summary>
internal sealed record AgentSuiteEntry(string Id, AgentTaskKind Kind, AgentScenarioLevel Level, AgentOutcome Outcome, string Detail);

/// <summary>
/// The agent task suite (T36.09.02, FR-TST-410): runs every scenario at every level that it names, judges the resulting deck with the same checks, and adds up the outcomes by the kind of the task
/// and the level. The same goal gives the same deck at every level (FR-TST-412), so each deck is compared with that of the first level too.
/// </summary>
/// <param name="drivers">The drivers of the levels that can run.</param>
internal sealed class AgentTaskSuite(params IAgentLevelDriver[] drivers)
{
    /// <summary>Runs scenarios.</summary>
    /// <param name="scenarios">The scenarios.</param>
    /// <returns>The outcomes, in the order of the scenarios and the levels.</returns>
    internal async Task<AgentSuiteReport> RunAsync(IEnumerable<AgentScenario> scenarios)
    {
        var entries = new List<AgentSuiteEntry>();
        foreach (AgentScenario scenario in scenarios)
        {
            (AgentScenarioLevel Level, byte[] Deck)? first = null;
            foreach (AgentScenarioLevel level in scenario.Levels.Order())
            {
                (AgentOutcome outcome, string detail, byte[]? deck) = await RunAsync(scenario, level).ConfigureAwait(false);
                if (deck is not null && first is { } reference && CrossLevelConsistency.FindDifference(reference.Deck, deck) is { } difference)
                {
                    detail = $"The deck is not that of the {reference.Level.ToString().ToLowerInvariant()} level: {difference}" + (detail.Length == 0 ? string.Empty : "\n" + detail);
                    outcome = AgentOutcome.Failed;
                }

                first ??= deck is null ? null : (level, deck);
                entries.Add(new AgentSuiteEntry(scenario.Id, scenario.Kind, level, outcome, detail));
            }
        }

        return new AgentSuiteReport(entries);
    }

    /// <summary>Says which operation and which member of it a request error is about.</summary>
    internal static string Describe(RequestError error, JsonArray operations)
    {
        JsonNode? operation = error.OperationIndex is { } index && index < operations.Count ? operations[index] : null;
        string name = operation is JsonObject members && members["op"] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : "(none)";
        return $"The operation {name} does not fit its schema at {error.JsonPointer}: {error.Message}";
    }

    private async Task<(AgentOutcome Outcome, string Detail, byte[]? Deck)> RunAsync(AgentScenario scenario, AgentScenarioLevel level)
    {
        if (drivers.FirstOrDefault(driver => driver.Level == level) is not { } driver)
        {
            return (AgentOutcome.NoDriver, "No driver runs the level.", null);
        }

        byte[]? deck = null;
        if (scenario.StartCorpus is { } id)
        {
            Testing.Corpus.CorpusFile file = CorpusApi.Default.Files.Single(file => file.Id == id);
            if (!file.IsCached)
            {
                return (AgentOutcome.Inconclusive, "The corpus file " + id + " is not in the cache.", null);
            }

            deck = file.ReadAllBytes();
        }

        if (level != AgentScenarioLevel.Operation && FindBroken(scenario) is { } broken)
        {
            return (AgentOutcome.ScriptBroken, broken, null);
        }

        try
        {
            AgentLevelRun run = await driver.RunAsync(scenario, deck).ConfigureAwait(false);
            IReadOnlyList<string> problems = ScenarioChecks.Evaluate(scenario, run, deck);
            return problems.Count == 0 ? (AgentOutcome.Passed, string.Empty, run.Deck) : (AgentOutcome.Failed, string.Join('\n', problems), run.Deck);
        }
        catch (AgentStepException exception)
        {
            return (exception.IsScriptBroken ? AgentOutcome.ScriptBroken : AgentOutcome.Failed, exception.Message, null);
        }
        catch (ChatScriptException exception)
        {
            return (AgentOutcome.Diverged, exception.Message, null);
        }
    }

    // The calls of a scripted model have no names to fill in, so their operations can be read before anything runs.
    private static string? FindBroken(AgentScenario scenario)
    {
        foreach ((string place, JsonObject arguments) in scenario.ScriptedRequests)
        {
            JsonArray operations = arguments["ops"]!.AsArray();
            RequestReadResult read = RequestReader.Read(new JsonObject { ["ops"] = operations.DeepClone() }.ToJsonString(), OperationRegistry.Core);
            if (!read.Succeeded)
            {
                return place + ": " + string.Join("; ", read.Errors.Select(error => Describe(error, operations)));
            }
        }

        return null;
    }
}

/// <summary>The driver of the operation level: the scenario runner of chapter 38, without a model (FR-TST-412).</summary>
internal sealed class OperationLevelDriver : IAgentLevelDriver
{
    public AgentScenarioLevel Level => AgentScenarioLevel.Operation;

    public Task<AgentLevelRun> RunAsync(AgentScenario scenario, byte[]? corpusDeck)
    {
        Scenario script = scenario.Operations!;
        using var run = new ScenarioRun();
        Begin(run, scenario, corpusDeck);
        var results = new List<JsonNode?>();
        foreach (ScenarioStep step in script.Steps)
        {
            Execute(run, step);
            results.Add(run.LastResult?.DeepClone());
        }

        return Task.FromResult(new AgentLevelRun(run.Save()) { StepResults = results, LastBatch = run.LastBatch });
    }

    /// <summary>Makes the deck that every level of a scenario begins with.</summary>
    /// <param name="run">The run that gets the deck.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="corpusDeck">The file that it starts with, or <see langword="null"/> when <c>start</c> makes one.</param>
    internal static void Begin(ScenarioRun run, AgentScenario scenario, byte[]? corpusDeck)
    {
        if (corpusDeck is not null)
        {
            run.Open(corpusDeck);
        }
        else
        {
            Execute(run, new ScenarioStep(-1, ScenarioStepKind.Start, null, (JsonObject)scenario.Start.DeepClone(), [], []));
        }

        if (scenario.Preparation is { } preparation)
        {
            Execute(run, preparation);
            run.Open(run.Save());
        }
    }

    private static void Execute(ScenarioRun run, ScenarioStep step)
    {
        if (run.Execute(step) is not { } failure)
        {
            return;
        }

        string message = step + " failed: " + string.Join("; ", failure.Messages) + (failure.Operations.Count == 0 ? string.Empty : " (" + string.Join("; ", failure.Operations) + ")");
        throw run.LastRequestErrors.Count == 0
            ? new AgentStepException(message)
            : new AgentStepException(string.Join("; ", run.LastRequestErrors.Select(error => step + ": " + AgentTaskSuite.Describe(error, run.LastOperations))), isScriptBroken: true);
    }
}

/// <summary>What a run of the suite gave.</summary>
/// <param name="Entries">The outcome of each scenario at each level.</param>
internal sealed record AgentSuiteReport(IReadOnlyList<AgentSuiteEntry> Entries)
{
    /// <summary>Gets the entries that are neither passed nor inconclusive.</summary>
    internal IReadOnlyList<AgentSuiteEntry> Failures => [.. Entries.Where(static entry => entry.Outcome is not (AgentOutcome.Passed or AgentOutcome.Inconclusive))];

    /// <summary>Writes the pass rates by kind and level, and below them everything that did not pass.</summary>
    /// <returns>The Markdown text.</returns>
    internal string ToMarkdown()
    {
        AgentScenarioLevel[] levels = Enum.GetValues<AgentScenarioLevel>();
        StringBuilder text = new StringBuilder("# Agent task suite\n\n| Task | ").AppendJoin(" | ", levels.Select(Name)).Append(" |\n|---|");
        foreach (AgentScenarioLevel _ in levels)
        {
            text.Append("---|");
        }

        text.Append('\n');
        foreach (AgentTaskKind kind in Enum.GetValues<AgentTaskKind>())
        {
            text.Append("| ").Append(Name(kind)).Append(" | ").AppendJoin(" | ", levels.Select(level => Rate(kind, level))).Append(" |\n");
        }

        foreach (AgentSuiteEntry entry in Entries.Where(static entry => entry.Outcome != AgentOutcome.Passed))
        {
            text.Append("\n## ").Append(entry.Id).Append(" (").Append(Name(entry.Level)).Append("): ").Append(Name(entry.Outcome)).Append("\n\n").Append(entry.Detail).Append('\n');
        }

        return text.ToString();
    }

    // "2 of 3 (67%)"; a scenario that could not run because of a missing file counts on neither side.
    private string Rate(AgentTaskKind kind, AgentScenarioLevel level)
    {
        AgentSuiteEntry[] ran = [.. Entries.Where(entry => entry.Kind == kind && entry.Level == level && entry.Outcome != AgentOutcome.Inconclusive)];
        int passed = ran.Count(static entry => entry.Outcome == AgentOutcome.Passed);
        return ran.Length == 0 ? "none" : string.Create(CultureInfo.InvariantCulture, $"{passed} of {ran.Length} ({100 * passed / ran.Length}%)");
    }

    private static string Name<T>(T value)
        where T : struct, Enum
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }
}
