// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary><c>lint_presentation</c>: the findings of the <see cref="DeckLinter"/>, with those that need text layout.</summary>
internal sealed class LintTool(ToolsetOptions options) : Tool<LintArguments>(s_definition.Value, options, ToolJsonContext.Default.LintArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "lint_presentation",
        "Check presentation",
        "Checks a deck for problems such as text that overflows, low contrast and missing alt text. Many findings have suggestedOps to pass to apply_operations. Example: {\"minSeverity\":\"warning\"}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "scope": { "type": "array", "items": { "type": "string" }, "description": "Refs to check, such as slide:256; the whole deck by default." },
            "rules": { "type": "array", "minItems": 1, "items": { "type": "string", "pattern": "^PSL[0-9]{4}$" }, "description": "Codes of the only rules to run, such as PSL3820." },
            "targetFormats": { "type": "array", "minItems": 1, "uniqueItems": true, "items": { "type": "string", "enum": ["ppt", "pps", "pot", "odp", "otp", "fodp"] }, "description": "Formats that the deck will be saved in. Reports what a save would lose (PSL2201 to PSL2203, PSL2301 to PSL2303), which takes about as long as the save." },
            "ruleSet": { "type": "string", "pattern": "^export:(pdf|xps|svg|emf|png|jpeg|tiff|gif|html|html5|markdown|xaml|frames)(:.+)?$", "description": "Also checks what an export would lose or refuse: export: and the format, for pdf also a compliance, such as export:pdf:pdfa-2b." },
            "minSeverity": { "type": "string", "enum": ["info", "warning", "error"], "default": "info", "description": "The least severity to report." },
            "maxFindings": { "type": "integer", "minimum": 1, "maximum": 1000, "default": 200, "description": "The most findings to return." }
            """),
        ToolSchemas.Published("lint-report"),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(LintArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(ResolveDeck(arguments.Deck), Lint, cancellationToken).ConfigureAwait(false);

        ToolOutcome Lint(OpenDeck deck)
        {
            var lint = new LintOptions
            {
                Scope = ResolveRefs(deck.Presentation, arguments.Scope, "/scope"),
                Limits = Session.Options.Limits,
                TargetFormats = arguments.TargetFormats,
            };
            if (arguments.RuleSet is { } profile)
            {
                if (!ExportLintProfile.TryParse(profile, out _))
                {
                    throw new ToolFailureException(ToolError.Of(PsaCodes.SchemaViolation, "The rule set is not known.") with
                    {
                        Pointer = "/ruleSet",
                        Hint = "Use export: and a format (" + string.Join(", ", ExportLintProfile.Formats) + "), for pdf with a compliance after another colon, such as export:pdf:pdfa-2b.",
                    });
                }

                lint = lint with { Profile = profile };
            }

            if (arguments.Rules is { } rules)
            {
                var enabled = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
                for (int i = 0; i < rules.Count; i++)
                {
                    if (!deck.Linter.Registry.TryGetRule(rules[i], out _))
                    {
                        throw new ToolFailureException(ToolError.Of(PsaCodes.UnknownTarget, "No lint rule has the code " + rules[i] + ".") with
                        {
                            Pointer = "/rules/" + MessageText.Invariant(i),
                            Target = rules[i],
                            Hint = "Leave rules out to run all of them.",
                        });
                    }

                    enabled[rules[i]] = new LintRuleSettings { Enabled = true };
                }

                lint = lint with { Rules = enabled, OnlyEnabledRules = true };
            }

            LintReport report = deck.Linter.Lint(deck.Presentation, lint, cancellationToken);
            LintFinding[] findings = [.. report.Findings.Where(finding => finding.Severity >= arguments.MinSeverity)];
            LintFinding[] shown = findings.Length > arguments.MaxFindings ? findings[..arguments.MaxFindings] : findings;
            string text = new LintReport(report.Version, report.IsLayoutAvailable, shown, [.. report.Notes]).ToJson(Session.Options.Operations);
            var budget = new ResultBudget(Options.MaxResultTokens, Options.Tokens);
            TrimmableList[] lists = [TrimmableList.Of("notes", "ref"), TrimmableList.Of("findings", "ref")];
            if (shown.Length < findings.Length && budget.Fits(text))
            {
                System.Text.Json.Nodes.JsonObject root = ToolJson.Read(text);
                budget.AddOmitted(root, findings.Length - shown.Length, findings[shown.Length..].Select(static finding => finding.Ref.ToString()));
                text = ToolJson.Write(root);
            }

            return new ToolOutcome(budget.Fit(text, lists)) { Deck = deck.Handle };
        }
    }
}
