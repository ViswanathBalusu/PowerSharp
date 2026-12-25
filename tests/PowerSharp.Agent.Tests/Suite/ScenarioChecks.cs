// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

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
    /// <param name="corpusDeck">The file that the scenario starts with, or <see langword="null"/> when <c>start</c> makes one.</param>
    /// <returns>What does not hold, in the order of the checks.</returns>
    internal static IReadOnlyList<string> Evaluate(AgentScenario scenario, AgentLevelRun run, byte[]? corpusDeck)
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

            if (check.Subject == AgentCheckSubject.Text)
            {
                problems.AddRange(CheckResult(check, Paragraphs(deck.Deck)));
                continue;
            }

            if (check.Subject == AgentCheckSubject.Changes)
            {
                problems.AddRange(CheckParts(scenario, run, corpusDeck, check).Select(message => place + ": " + message));
                continue;
            }

            (ScenarioStepKind kind, JsonObject body) = Look(check, deck);
            if (deck.Execute(new ScenarioStep(i, kind, null, body, [], [])) is { } failure)
            {
                problems.AddRange(failure.Messages.Select(message => place + ": " + message));
                problems[^1] += Below(failure.Diff);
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
        return check.Expect.Select(assertion => assertion.Check(result, static (node, _) => node?.DeepClone())).OfType<(string Message, string Diff)>().Select(static failed => failed.Message + Below(failed.Diff));
    }

    // What was found goes below the message, so that the report alone says what is wrong.
    private static string Below(string diff)
    {
        return diff.Length == 0 ? string.Empty : "\n" + diff.TrimEnd('\n');
    }

    // Every paragraph of the slides and their notes. The names of the members are those of the operations that set them.
    private static JsonObject Paragraphs(Presentation deck)
    {
        var paragraphs = new JsonArray();
        foreach (Slide slide in deck.Slides)
        {
            foreach (Shape shape in slide.Shapes.Descendants().Concat(slide.Notes?.Shapes.Descendants() ?? []))
            {
                foreach (Paragraph paragraph in Bodies(shape).SelectMany(static body => body.Paragraphs))
                {
                    paragraphs.Add(new JsonObject
                    {
                        ["ref"] = ElementRef.Of(paragraph).ToString(),
                        ["text"] = paragraph.Text,
                        ["rtl"] = paragraph.Properties.RightToLeft ?? false,
                        ["runs"] = new JsonArray([.. paragraph.Runs.Select(static run => new JsonObject
                        {
                            ["text"] = run.Text,
                            ["language"] = run.Properties.Language,
                            ["bold"] = run.Properties.Bold ?? false,
                            ["italic"] = run.Properties.Italic ?? false,
                            ["link"] = run.Properties.ClickHyperlink?.Url,
                        })]),
                    });
                }
            }
        }

        return new JsonObject { ["paragraphs"] = paragraphs };
    }

    private static IEnumerable<TextBody> Bodies(Shape shape)
    {
        return shape switch
        {
            Table table => table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody).OfType<TextBody>(),
            AutoShape { TextBody: { } body } => [body],
            _ => [],
        };
    }

    private static IEnumerable<string> CheckParts(AgentScenario scenario, AgentLevelRun run, byte[]? corpusDeck, AgentCheck check)
    {
        using var start = new ScenarioRun();
        OperationLevelDriver.Begin(start, scenario, corpusDeck);
        IReadOnlyList<string> changed = CrossLevelConsistency.DifferingParts(start.Save(), run.Deck);
        return
        [
            .. changed.Except(check.Only).Select(static part => part + " is not as in the starting deck."),
            .. check.Only.Except(changed).Select(static part => part + " is as in the starting deck."),
        ];
    }
}
