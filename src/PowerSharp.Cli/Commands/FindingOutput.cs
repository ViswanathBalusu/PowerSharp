// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;

namespace PowerSharp.Cli.Commands;

/// <summary>Writes the findings of <c>validate</c> and <c>lint</c> through the <see cref="OutputFormatTable"/>.</summary>
internal static class FindingOutput
{
    /// <summary>Checks the files that the user wants the findings in, before the work starts.</summary>
    public static void Check(CommandContext context)
    {
        foreach (OptionSpec option in context.Formats.Options)
        {
            if (context.Line.Get(option.Name) is { } path)
            {
                OutputGuard.Check(path, context.Options.Overwrite);
            }
        }
    }

    /// <summary>Writes the findings to the standard output and to those files.</summary>
    /// <returns>The exit code.</returns>
    public static int Write(CommandContext context, FindingReport report)
    {
        WriteFiles(context, report);
        using var text = new MemoryStream();
        context.Formats.Get(context.Options.Json ? OutputFormatTable.Json : OutputFormatTable.Text).Write(report, text);
        context.Output.Bytes(text.ToArray());
        foreach (InputFindings input in report.Inputs)
        {
            if (input.Failure is { } failure)
            {
                return failure.ExitCode;
            }
        }

        return report.Counted > 0 ? ExitCodes.Findings : ExitCodes.Success;
    }

    /// <summary>Writes the findings to the files that the user wants them in, and nothing to the standard output.</summary>
    public static void WriteFiles(CommandContext context, FindingReport report)
    {
        foreach (FindingFormat format in context.Formats.Formats)
        {
            if (format.Option is { } option && context.Line.Get(option.Name) is { } path)
            {
                string full = Path.GetFullPath(path);
                using AtomicOutputSet files = OutputGuard.Open(Path.GetDirectoryName(full)!, context.Options.Overwrite);
                using (Stream stream = files.CreateFile(Path.GetFileName(full), "application/octet-stream"))
                {
                    format.Write(report, stream);
                }

                files.Commit();
            }
        }
    }

    /// <summary>Adds the options of the forms to those of a command.</summary>
    public static IReadOnlyList<OptionSpec> With(OutputFormatTable formats, params IReadOnlyList<OptionSpec> options)
    {
        return [.. options, .. formats.Options];
    }
}
