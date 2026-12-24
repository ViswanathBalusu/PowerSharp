// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Reporting.Sarif;

namespace PowerSharp.Cli.Commands;

/// <summary>The form <c>--sarif</c> of findings (FR-ENH-182): a SARIF 2.1.0 log with one run for each input.</summary>
internal static class SarifOutput
{
    /// <summary>Gets the form, for the commands with findings.</summary>
    public static FindingFormat Format { get; } = new("sarif", new OptionSpec("sarif", "Write the findings to this file as SARIF 2.1.0 too.", "path"), Write);

    private static void Write(FindingReport report, Stream output)
    {
        JsonNode? log = null;
        foreach (InputFindings input in report.Inputs)
        {
            JsonNode one = JsonNode.Parse(input.Findings.ToSarif(new SarifOptions { SourcePath = input.Input, Presentation = input.Presentation }))!;
            JsonArray runs = one["runs"]!.AsArray();
            if (input.Failure is { } failure)
            {
                // Without this the run looks like one that found nothing.
                runs[0]!["invocations"] = new JsonArray(new JsonObject
                {
                    ["executionSuccessful"] = false,
                    ["toolExecutionNotifications"] = new JsonArray(new JsonObject { ["level"] = "error", ["message"] = new JsonObject { ["text"] = failure.Message } }),
                });
            }

            if (log is null)
            {
                log = one;
            }
            else
            {
                JsonNode run = runs[0]!;
                runs.RemoveAt(0);
                log["runs"]!.AsArray().Add(run);
            }
        }

        output.Write(Encoding.UTF8.GetBytes(log!.ToJsonString() + "\n"));
    }
}
