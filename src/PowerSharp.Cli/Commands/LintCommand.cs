// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;

namespace PowerSharp.Cli.Commands;

/// <summary><c>lint</c> (FR-LOW-151): the findings of the <see cref="DeckLinter"/> with those that need text layout, as the tool <c>lint_presentation</c> gives them.</summary>
internal static class LintCommand
{
    private static readonly (string Word, DiagnosticSeverity Value)[] s_severities =
        [("info", DiagnosticSeverity.Info), ("warning", DiagnosticSeverity.Warning), ("error", DiagnosticSeverity.Error)];

    /// <summary>Makes the command.</summary>
    public static CommandSpec Create(OutputFormatTable formats)
    {
        return new CommandSpec(
            "lint",
            "Check a presentation for problems such as text that overflows or low contrast.",
            "<input> [--rules list] [--min-severity level] [--config file] [--fix -o output]",
            1,
            1,
            FindingOutput.With(
                formats,
                new("rules", "Run only these rules, such as PSL3801,PSL3820.", "list"),
                new("min-severity", "The least severity to report and to fail on: info (default), warning or error.", "level"),
                new("config", "A JSON file with rules, severities and thresholds, of the schema lint-config.", "file"),
                new("fix", "Apply the corrections that the findings suggest and report what is left."),
                new("output", "The corrected presentation. By default the input is replaced, which needs --overwrite.", "path", 'o')),
            Run);
    }

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        bool fixes = context.Line.Has("fix");
        if (!fixes && context.Line.Has("output"))
        {
            throw new UsageException("The option --output needs --fix.");
        }

        FindingOutput.Check(context);
        DocumentOutput? output = fixes ? DocumentOutput.Of(context.Line.Get("output") ?? input, context.Options.Overwrite) : null;
        using var tools = new DeckTools(context);
        JsonElement? config = context.Line.Get("config") is { } path ? OptionsFile.Read(path, OptionsFile.LintConfig) : null;
        LintOptions options = Options(context, tools.Linter.Registry, config);
        DiagnosticSeverity threshold = context.Line.GetChoice("min-severity", s_severities)
            ?? (Member(config, "minSeverity")?.GetString() is { } word ? s_severities.First(item => item.Word == word).Value : DiagnosticSeverity.Info);

        using Presentation presentation = output is null ? context.Load(input) : output.Load(context, input);
        LintReport report = tools.Linter.Lint(presentation, options, context.Token);
        if (output is not null)
        {
            Fix(context, tools, presentation, report, threshold);
            report = tools.Linter.Lint(presentation, options, context.Token);
            output.Save(context, presentation);
        }

        string shown = InputFiles.Display(Path.GetFullPath(input), input);
        IReadOnlyList<Finding> findings = report.ToFindings();
        var counted = findings.Where(finding => finding.Level >= threshold).ToList();
        string json = Filter(report.ToJson(tools.Engine.Registry), report, threshold);
        int exitCode = FindingOutput.Write(context, new FindingReport("lint", threshold, [new InputFindings(shown, counted, null, presentation)], json));
        foreach (LintNote note in report.Notes)
        {
            context.Output.Note(note.Message);
        }

        if (output is not null)
        {
            context.Output.Done(shown + " -> " + output.Display());
        }

        return exitCode;
    }

    // Each finding on its own: when one correction cannot be applied any more because of another, the rest still is.
    private static void Fix(CommandContext context, DeckTools tools, Presentation presentation, LintReport report, DiagnosticSeverity threshold)
    {
        int applied = 0;
        int failed = 0;
        foreach (LintFinding finding in report.Findings)
        {
            if (finding.Severity < threshold || finding.SuggestedOps.Count == 0)
            {
                continue;
            }

            var request = new ApplyRequest(finding.SuggestedOps, ApplyOptions.Default with { Lint = false, ReturnDiff = false });
            if (tools.Apply(context, presentation, request).Status == ApplyStatus.Applied)
            {
                applied++;
            }
            else
            {
                failed++;
            }
        }

        string rest = failed == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {failed} could not be");
        context.Output.Note(string.Create(CultureInfo.InvariantCulture, $"{applied} corrections were applied{rest}."));
    }

    private static LintOptions Options(CommandContext context, LintRuleRegistry registry, JsonElement? config)
    {
        var rules = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
        if (Member(config, "rules") is { } configured)
        {
            foreach (JsonProperty rule in configured.EnumerateObject())
            {
                rules[Known(rule.Name)] = Settings(rule.Name, rule.Value);
            }
        }

        bool onlyEnabled = Member(config, "onlyEnabledRules")?.GetBoolean() == true;
        if (context.Line.Get("rules") is { } list)
        {
            // The command line names the rules; what the file says about them stays.
            string[] ids = list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (ids.Length == 0)
            {
                throw new UsageException("The value of --rules is a list of codes, such as PSL3801,PSL3820.");
            }

            var named = new Dictionary<string, LintRuleSettings>(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                named[Known(id)] = (rules.TryGetValue(id, out LintRuleSettings? settings) ? settings : new LintRuleSettings()) with { Enabled = true };
            }

            rules = named;
            onlyEnabled = true;
        }

        LintOptions options = LintOptions.Default with { Rules = rules, OnlyEnabledRules = onlyEnabled, Limits = context.Options.Limits };
        return Member(config, "maxFindingsPerRule") is { } most ? options with { MaxFindingsPerRule = most.GetInt32() } : options;

        string Known(string id)
        {
            return registry.TryGetRule(id, out _) ? id : throw new UsageException("No lint rule has the code " + (id.Length <= 16 ? "'" + id + "'" : "that is given") + ".");
        }

        LintRuleSettings Settings(string id, JsonElement value)
        {
            var settings = new LintRuleSettings();
            if (value.TryGetProperty("enabled", out JsonElement enabled))
            {
                settings = settings with { Enabled = enabled.GetBoolean() };
            }

            if (value.TryGetProperty("severity", out JsonElement severity))
            {
                settings = settings with { Severity = s_severities.First(item => item.Word == severity.GetString()).Value };
            }

            if (value.TryGetProperty("thresholds", out JsonElement thresholds))
            {
                _ = registry.TryGetRule(id, out LintRuleDescriptor? rule);
                foreach (JsonProperty threshold in thresholds.EnumerateObject())
                {
                    if (!rule!.Thresholds.Any(known => known.Name == threshold.Name))
                    {
                        throw new UsageException(
                            "The rule " + id + " has no threshold with a name of the file. "
                            + (rule.Thresholds.Count == 0 ? "It has none." : "It has " + string.Join(", ", rule.Thresholds.Select(static known => known.Name)) + "."));
                    }
                }

                settings = settings with
                {
                    Thresholds = thresholds.EnumerateObject().ToDictionary(static threshold => threshold.Name, static threshold => threshold.Value.GetDouble(), StringComparer.Ordinal),
                };
            }

            return settings;
        }
    }

    private static JsonElement? Member(JsonElement? config, string name)
    {
        return config is { } options && options.TryGetProperty(name, out JsonElement value) ? value : null;
    }

    // Leaves out the findings below the threshold; the rest is the JSON of the library as it is.
    private static string Filter(string json, LintReport report, DiagnosticSeverity threshold)
    {
        if (report.Findings.All(finding => finding.Severity >= threshold))
        {
            return json;
        }

        using var document = JsonDocument.Parse(json);
        return JsonText.Write(writer =>
        {
            foreach (JsonProperty member in document.RootElement.EnumerateObject())
            {
                if (member.Name != "findings")
                {
                    member.WriteTo(writer);
                    continue;
                }

                int index = 0;
                writer.Array("findings", member.Value.EnumerateArray().Where(_ => report.Findings[index++].Severity >= threshold), item => item.WriteTo(writer));
            }
        });
    }
}
