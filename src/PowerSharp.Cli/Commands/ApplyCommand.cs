// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Cli.Output;

namespace PowerSharp.Cli.Commands;

/// <summary><c>apply</c> (FR-LOW-150): a batch of operations as the tool <c>apply_operations</c> takes it, and its <see cref="ApplyResult"/>.</summary>
internal static class ApplyCommand
{
    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "apply",
        "Change a presentation with a batch of operations.",
        "<input> --ops <file or -> [-o output] [--dry-run] [--if-match-version n] [--non-atomic] [--no-lint]",
        1,
        1,
        [
            new("ops", "The JSON file with the operations; - reads the standard input.", "file"),
            new("output", "The presentation to write. By default the input is replaced, which needs --overwrite.", "path", 'o'),
            new("dry-run", "Check and report only."),
            new("if-match-version", "Apply only when the presentation has this version.", "n"),
            new("non-atomic", "Keep the operations that succeed when others fail."),
            new("no-lint", "Do not check the changed slides."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        string batch = context.Line.Require("ops");
        if (batch == "-" && context.Line.Has("password-stdin"))
        {
            throw new UsageException("The standard input has the operations or the password, not both: use --password-env.");
        }

        bool isDryRun = context.Line.Has("dry-run");
        if (isDryRun && context.Line.Has("output"))
        {
            throw new UsageException("The option --dry-run writes nothing, so it excludes --output.");
        }

        int? version = context.Line.GetNumber("if-match-version", 0, int.MaxValue);
        DocumentOutput? output = isDryRun ? null : DocumentOutput.Of(context.Line.Get("output") ?? input, context.Options.Overwrite);
        const long Most = RequestLimits.DefaultMaxRequestBytes;
        const string TooGreat = "The batch is greater than 16 MiB.";
        byte[] json = batch == "-" ? InputFiles.Read(() => InputFiles.ReadAll(context.Host.Input, Most, TooGreat)) : InputFiles.ReadAll(batch, Most, TooGreat);
        using Presentation presentation = output is null ? context.Load(input) : output.Load(context, input);
        using var tools = new DeckTools(context);
        ApplyResult result;
        if (RequestReader.Read(json, tools.Engine.Registry, RequestLimits.Default) is { Request: { } request })
        {
            ApplyOptions options = request.Options;
            request = new ApplyRequest(
                request.Operations,
                options with
                {
                    DryRun = isDryRun || options.DryRun,
                    IfMatchVersion = version ?? options.IfMatchVersion,
                    Atomic = options.Atomic && !context.Line.Has("non-atomic"),
                    Lint = options.Lint && !context.Line.Has("no-lint"),
                    Resources = new ImportFileResolver(batch == "-" ? "." : Path.GetDirectoryName(Path.GetFullPath(batch))!),
                });
            result = tools.Apply(context, presentation, request);
        }
        else
        {
            // The engine reports the errors of the request with the version of the deck, as it does for the tool.
            result = tools.Engine.ApplyJson(presentation, json, RequestLimits.Default);
        }

        bool isRejected = result.Status == ApplyStatus.Rejected;
        bool saves = output is not null && !isRejected && !result.IsDryRun;
        if (saves)
        {
            output!.Save(context, presentation);
        }

        context.Output.Json(result.ToJson(tools.Engine.Registry));
        Print(context.Output, result);
        if (saves)
        {
            context.Output.Done(InputFiles.Display(Path.GetFullPath(input), input) + " -> " + output!.Display());
        }

        return isRejected ? ExitCodes.Findings : ExitCodes.Success;
    }

    private static void Print(ConsoleOutput output, ApplyResult result)
    {
        output.Line(string.Create(
            CultureInfo.InvariantCulture,
            $"{(result.IsDryRun ? "dry run: " : string.Empty)}{ConsoleOutput.Camel(result.Status)}, {result.Operations.Count} operations, version {result.VersionBefore} -> {result.VersionAfter}"));
        foreach (OperationResult operation in result.Operations)
        {
            output.Line(string.Create(CultureInfo.InvariantCulture, $"  {operation.Index}: {operation.Op} {ConsoleOutput.Camel(operation.Status)}")
                + Refs(" created", operation.Created) + Refs(" changed", operation.Changed) + Refs(" deleted", operation.Deleted));
        }

        foreach (OpError error in result.Errors)
        {
            output.Line("  error " + error.Code + " " + error.JsonPointer + ": " + error.Message + (error.Hint is null ? string.Empty : " " + error.Hint));
        }

        foreach (AgentInterface.Lint.LintFinding finding in result.Lint?.Findings ?? [])
        {
            output.Line("  " + ConsoleOutput.Name(finding.Severity) + " " + finding.RuleId + ": " + finding.Message + " [" + finding.Ref + "]");
        }
    }

    private static string Refs(string title, System.Collections.Generic.IReadOnlyList<AgentInterface.ElementRef> refs)
    {
        return refs.Count == 0 ? string.Empty : title + " " + string.Join(", ", refs);
    }
}
