// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;

namespace PowerSharp.Agent.Tests.Suite;

/// <summary>
/// Judges the deck that a run has left behind (FR-TST-413): it is opened from its file and looked at with the steps of the scenario runner, so that a check means the same as an assertion of a
/// step. Nothing here sees the text of a model.
/// </summary>
internal static class ScenarioChecks
{
    /// <summary>Checks a run.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="run">What the driver of a level gave.</param>
    /// <returns>What does not hold, in the order of the checks.</returns>
    internal static IReadOnlyList<string> Evaluate(AgentScenario scenario, AgentLevelRun run)
    {
        var problems = new List<string>();
        using var deck = new ScenarioRun();
        deck.Open(run.Deck);
        for (int i = 0; i < scenario.Checks.Count; i++)
        {
            AgentCheck check = scenario.Checks[i];
            string place = "/checks/" + i.ToString(CultureInfo.InvariantCulture);
            if (check.Subject == AgentCheckSubject.Result)
            {
                // Only the operation level has steps; for the others the deck is judged by the checks beside this one.
                if (run.StepResults is { } results)
                {
                    problems.AddRange(CheckResult(check, check.Step is { } step ? results[step] : run.LastBatch));
                }

                continue;
            }

            (ScenarioStepKind kind, JsonObject body) = Look(check, deck);
            if (deck.Execute(new ScenarioStep(i, kind, null, body, [], [])) is { } failure)
            {
                problems.AddRange(failure.Messages.Select(message => place + ": " + message));
            }
            else if (check.Subject == AgentCheckSubject.Lint)
            {
                problems.AddRange(deck.LastResult!["findings"]!.AsArray().Select(finding => $"{place}: {finding!["ruleId"]} finds: {finding["message"]}"));
            }
            else
            {
                problems.AddRange(CheckResult(check, deck.LastResult));
            }
        }

        return problems;
    }

    private static (ScenarioStepKind Kind, JsonObject Body) Look(AgentCheck check, ScenarioRun deck)
    {
        switch (check.Subject)
        {
            case AgentCheckSubject.View:
                return (ScenarioStepKind.Describe, new JsonObject { ["detail"] = check.Detail ?? "content" });
            case AgentCheckSubject.Lint:
                return (ScenarioStepKind.Lint, new JsonObject { ["rules"] = new JsonArray([.. check.Absent.Select(static rule => JsonValue.Create(rule))]) });
            default:
                _ = deck.Execute(new ScenarioStep(0, ScenarioStepKind.Describe, null, new JsonObject { ["detail"] = "outline", ["includeHidden"] = true }, [], []));
                JsonArray slides = deck.LastResult!["deck"]!["slides"]!.AsArray();
                int number = check.Slide!.Value;

                // A slide that is not there has no ref; the step says so.
                string slide = number <= slides.Count ? (string)slides[number - 1]!["ref"]! : "slide:0";
                return (ScenarioStepKind.Render, new JsonObject { ["slide"] = slide });
        }
    }

    private static IEnumerable<string> CheckResult(AgentCheck check, JsonNode? result)
    {
        return check.Expect.Select(assertion => assertion.Check(result, static (node, _) => node?.DeepClone())).OfType<(string Message, string Diff)>().Select(static failed => failed.Message);
    }
}
