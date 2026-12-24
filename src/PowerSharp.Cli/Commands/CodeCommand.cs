// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;
using PowerSharp.DeckAsCode;

namespace PowerSharp.Cli.Commands;

/// <summary><c>code export</c> and <c>code import</c> (FR-ENH-025): a presentation as text files that version control compares, and back.</summary>
internal static class CodeCommand
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "code",
        "Write a presentation as a folder of JSON files and media for version control, or make it from one.",
        "export <deck> <folder> | import <folder> <deck> [--single-file]",
        3,
        3,
        [
            new("single-file", "Use one JSON file with the media in it instead of a folder."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        return context.Line.Arguments[0] switch
        {
            "export" => Export(context, context.Line.Arguments[1], context.Line.Arguments[2], context.Line.Has("single-file")),
            "import" => Import(context, context.Line.Arguments[1], context.Line.Arguments[2], context.Line.Has("single-file")),
            _ => throw new UsageException("The command 'code' needs 'export' or 'import' first."),
        };
    }

    private static int Export(CommandContext context, string deck, string target, bool singleFile)
    {
        string input = InputFiles.Single(deck);
        if (singleFile)
        {
            OutputGuard.Check(target, context.Options.Overwrite);
        }
        else if (File.Exists(target))
        {
            throw new CliException(ExitCodes.Output, "The output is a file. Use --single-file to write one: " + target);
        }
        else if (!context.Options.Overwrite && Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any(static entry => !Path.GetFileName(entry).StartsWith('.')))
        {
            throw new CliException(ExitCodes.Output, "The folder is not empty: " + target + ". Use --overwrite to replace the presentation in it.");
        }

        using Presentation presentation = context.Load(input);
        if (singleFile)
        {
            string full = Path.GetFullPath(target);
            using AtomicOutputSet files = OutputGuard.Open(Path.GetDirectoryName(full)!, context.Options.Overwrite);
            using (Stream stream = files.CreateFile(Path.GetFileName(full), "application/json"))
            {
                stream.Write(s_utf8.GetBytes(DeckAsCodeExporter.ToSingleFile(presentation).Json));
            }

            files.Commit();
        }
        else
        {
            DeckAsCodeExporter.ToFolder(presentation, target);
        }

        return Finish(context, input, InputFiles.Display(Path.GetFullPath(target), target), presentation.Slides.Count);
    }

    private static int Import(CommandContext context, string source, string deck, bool singleFile)
    {
        var output = DocumentOutput.Of(deck, context.Options.Overwrite);
        if (!singleFile && !Directory.Exists(source))
        {
            throw new CliException(ExitCodes.Input, File.Exists(source) ? "The input is a file. Use --single-file to read one: " + source : "The input does not exist: " + source);
        }

        long most = DeckAsCodeLimits.Default.MaxTotalBytes;
        using Presentation presentation = singleFile
            ? InputFiles.Read(() => DeckAsCodeImporter.FromSingleFile(s_utf8.GetString(InputFiles.ReadAll(InputFiles.Single(source), most, "The file is larger than the limit."))))
            : InputFiles.Read(() => DeckAsCodeImporter.FromFolder(source));
        context.Token.ThrowIfCancellationRequested();
        output.Save(context, presentation);
        return Finish(context, source, output.Display(), presentation.Slides.Count);
    }

    private static int Finish(CommandContext context, string input, string output, int slides)
    {
        string shown = InputFiles.Display(Path.GetFullPath(input), input);
        context.Output.Done(string.Create(CultureInfo.InvariantCulture, $"{shown} -> {output}: {slides} {(slides == 1 ? "slide" : "slides")}"));
        context.Output.Json(Output.JsonText.Write(writer =>
        {
            writer.WriteString("input", shown);
            writer.WriteString("output", output);
            writer.WriteNumber("slideCount", slides);
        }));
        return ExitCodes.Success;
    }
}
