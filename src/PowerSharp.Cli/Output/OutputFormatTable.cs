// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Cli.Parsing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;

namespace PowerSharp.Cli.Output;

/// <summary>The findings of one input.</summary>
/// <param name="Input">The input as it is shown.</param>
/// <param name="Findings">What was found.</param>
/// <param name="Failure">Why the input could not be checked, or <see langword="null"/>.</param>
/// <param name="Presentation">The presentation while it is open, for the places of the findings, or <see langword="null"/>.</param>
internal sealed record InputFindings(string Input, IReadOnlyList<Finding> Findings, Failure? Failure = null, Presentation? Presentation = null);

/// <summary>The findings of a command, for every output format.</summary>
/// <param name="Command">The name of the command.</param>
/// <param name="Threshold">The least severity that counts for the exit code.</param>
/// <param name="Inputs">The inputs, in the order of the command line.</param>
/// <param name="Json">The JSON of the command when its result has a published schema of its own, or <see langword="null"/> for the JSON of <c>findings</c>.</param>
internal sealed record FindingReport(string Command, DiagnosticSeverity Threshold, IReadOnlyList<InputFindings> Inputs, string? Json = null)
{
    /// <summary>Gets the number of findings that count for the exit code.</summary>
    public int Counted => Inputs.Sum(input => input.Findings.Count(finding => finding.Level >= Threshold));
}

/// <summary>A form in which findings are written.</summary>
/// <param name="Name">The name.</param>
/// <param name="Option">The option of the commands that writes the form to a file, or <see langword="null"/> for a form that the standard output has.</param>
/// <param name="Write">Writes the findings.</param>
internal sealed record FindingFormat(string Name, OptionSpec? Option, Action<FindingReport, Stream> Write);

/// <summary>
/// The forms of the findings of <c>validate</c> and <c>lint</c> (spec 34 section 6.9, AP6). A new form is one more entry: the commands get its option and write it, and neither the
/// parser nor a command changes.
/// </summary>
/// <param name="formats">The forms. The first two are those of the standard output, as text and as JSON.</param>
internal sealed class OutputFormatTable(params IReadOnlyList<FindingFormat> formats)
{
    internal const string Text = "text";
    internal const string Json = "json";

    /// <summary>Gets the forms of the program.</summary>
    public static OutputFormatTable Default { get; } = new(new FindingFormat(Text, null, WriteText), new FindingFormat(Json, null, WriteJson), Commands.SarifOutput.Format);

    /// <summary>Gets the forms.</summary>
    public IReadOnlyList<FindingFormat> Formats { get; } = formats;

    /// <summary>Gets the options that the forms add to the commands with findings.</summary>
    public IReadOnlyList<OptionSpec> Options { get; } = [.. formats.Select(static format => format.Option).OfType<OptionSpec>()];

    /// <summary>Gets a form by its name.</summary>
    public FindingFormat Get(string name)
    {
        return Formats.First(format => format.Name == name);
    }

    private static void WriteText(FindingReport report, Stream output)
    {
        var text = new StringBuilder();
        foreach (InputFindings input in report.Inputs)
        {
            foreach (Finding finding in input.Findings)
            {
                string place = finding.Refs.Count > 0 ? " [" + finding.Refs[0] + "]" : finding.PartNames.Count > 0 ? " [" + finding.PartNames[0] + "]" : string.Empty;
                _ = text.Append(input.Input).Append(": ").Append(ConsoleOutput.Name(finding.Level)).Append(' ').Append(finding.RuleId).Append(": ").Append(finding.Message).Append(place).Append('\n');
            }

            _ = input.Failure is { } failure
                ? text.Append(input.Input).Append(": not checked: ").Append(failure.Message).Append('\n')
                : text.Append(CultureInfo.InvariantCulture, $"{input.Input}: {input.Findings.Count} {(input.Findings.Count == 1 ? "finding" : "findings")}\n");
        }

        output.Write(Encoding.UTF8.GetBytes(ConsoleOutput.Clean(text.ToString())));
    }

    private static void WriteJson(FindingReport report, Stream output)
    {
        output.Write(Encoding.UTF8.GetBytes((report.Json ?? ToJson(report)) + "\n"));
    }

    // The schema schemas/cli/findings.
    private static string ToJson(FindingReport report)
    {
        return JsonText.Write(writer =>
        {
            writer.WriteString("command", report.Command);
            writer.WriteString("threshold", ConsoleOutput.Name(report.Threshold));
            writer.WriteNumber("counted", report.Counted);
            writer.Array("results", report.Inputs, input =>
            {
                writer.WriteStartObject();
                writer.WriteString("input", input.Input);
                writer.Array("findings", input.Findings, finding =>
                {
                    writer.WriteStartObject();
                    writer.WriteString("ruleId", finding.RuleId);
                    writer.WriteString("level", ConsoleOutput.Name(finding.Level));
                    writer.WriteString("message", finding.Message);
                    writer.Array("refs", finding.Refs, reference => writer.WriteStringValue(reference.ToString()));
                    writer.Array("partNames", finding.PartNames, writer.WriteStringValue);
                    writer.WriteStartObject("properties");
                    foreach (LintValue value in finding.Properties)
                    {
                        if (value.Number is { } number)
                        {
                            writer.WriteNumber(value.Name, number);
                        }
                        else
                        {
                            writer.WriteString(value.Name, value.Text);
                        }
                    }

                    writer.WriteEndObject();
                    writer.WriteEndObject();
                });
                if (input.Failure is { } failure)
                {
                    writer.Error(failure);
                }

                writer.WriteEndObject();
            });
        });
    }
}
