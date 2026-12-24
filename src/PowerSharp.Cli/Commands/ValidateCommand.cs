// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Cli.Output;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;

namespace PowerSharp.Cli.Commands;

/// <summary><c>validate</c> (FR-LOW-148): loads presentations and reports what had to be repaired and what the model finds, as findings.</summary>
internal static class ValidateCommand
{
    /// <summary>Makes the command.</summary>
    public static CommandSpec Create(OutputFormatTable formats)
    {
        return new CommandSpec(
            "validate",
            "Check that presentations load without repairs.",
            "<inputs> [--strict] [--recursive]",
            1,
            Converter.MaxBatchInputs,
            FindingOutput.With(
                formats,
                new("strict", "Fail on warnings too, not only on errors."),
                new("schema", "Check the parts against the schemas of the standard. Not part of this version."),
                new("recursive", "Read the folders in input folders too.")),
            Run);
    }

    private static int Run(CommandContext context)
    {
        if (context.Line.Has("schema"))
        {
            // The schema files need a review of their license first (D-087).
            throw new CliException(ExitCodes.Unsupported, "This version has no schema files, so --schema cannot be used.");
        }

        FindingOutput.Check(context);
        IReadOnlyList<InputFile> inputs = InputFiles.Expand(context.Line.Arguments, context.Line.Has("recursive"), context.Output.Note);
        if (inputs.Count == 0)
        {
            throw new CliException(ExitCodes.Input, "The folder has no presentation.");
        }

        var results = new List<InputFindings>(inputs.Count);
        foreach (InputFile input in inputs)
        {
            results.Add(Validate(context, input.Path));
        }

        return FindingOutput.Write(context, new FindingReport("validate", context.Line.Has("strict") ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, results));
    }

    private static InputFindings Validate(CommandContext context, string path)
    {
        string shown = InputFiles.Display(Path.GetFullPath(path), path);
        var sink = new CollectingDiagnosticsSink();
        List<Finding> findings = [];
        Failure? failure = null;
        try
        {
            context.Token.ThrowIfCancellationRequested();
            using Presentation presentation = InputFiles.Read(() => Presentation.Load(path, context.Options.ToLoadOptions(context.Password, sink)));
            findings.AddRange(presentation.ValidateModel().ToFindings());
        }
        catch (InputException exception)
        {
            failure = ErrorMapper.Map(exception);
            if (failure is null)
            {
                throw;
            }

            context.Output.Error(failure, shown);
        }

        // The repairs are findings, so they are not written as diagnostics as well.
        context.Output.Record(sink.Diagnostics);
        findings.InsertRange(0, sink.Diagnostics.ToFindings());
        return new InputFindings(shown, findings, failure);
    }
}
