// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using PowerSharp.Ai.Export;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;
using PowerSharp.Conversion.Export;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Cli.Commands;

/// <summary>
/// <c>convert</c> (FR-LOW-145): exports go through <see cref="ExportOperations"/> as those of the tool <c>export_presentation</c> do (FR-PDF-491), presentations, text and the
/// image formats that it does not have through <see cref="Converter"/>.
/// </summary>
internal static class ConvertCommand
{
    private static readonly (string Name, ExportFormat Format)[] s_formats =
        [.. Enum.GetValues<ExportFormat>().Select(static format => (NameOf(format), format)), ("txt", ExportFormat.Text), ("md", ExportFormat.Markdown), ("jpg", ExportFormat.Jpeg)];

    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "convert",
        "Convert presentations to other formats.",
        "<inputs> [-o path] [--to format] [options]",
        1,
        Converter.MaxBatchInputs,
        [
            new("output", "The output file; or its folder, for several inputs. By default next to the input.", "path", 'o'),
            new("to", "The format, such as pdf, pptx, odp, html5, png, svg, markdown or text. By default from the extension of the output.", "format"),
            new("slides", "The slides, such as 1-3,5,8-. All by default.", "list"),
            new("include-hidden", "Write hidden slides too."),
            new("options", "A JSON file with options of the schema convert-options. Options of the command line come first.", "file"),
            new("name-pattern", "The names of files with one slide each: {name}, {number}, {index}, {id} and {ext}.", "pattern"),
            new("parallel", "How many inputs are converted at the same time; for one input, how many slides.", "n"),
            new("recursive", "Read the folders in input folders too."),
        ],
        Run);

    /// <summary>Finds a format by its name or extension.</summary>
    /// <exception cref="PowerSharpException">No format has the name.</exception>
    internal static ExportFormat FindFormat(string name)
    {
        foreach ((string known, ExportFormat format) in s_formats)
        {
            if (string.Equals(known, name, StringComparison.OrdinalIgnoreCase))
            {
                return format;
            }
        }

        return ExportFormats.FromExtension(name);
    }

    /// <summary>Gets the name of a format: <c>TiffPerSlide</c> is <c>tiff-per-slide</c>.</summary>
    internal static string NameOf(ExportFormat format)
    {
        return JsonNamingPolicy.KebabCaseLower.ConvertName(format.ToString());
    }

    private static int Run(CommandContext context)
    {
        var settings = Settings.Read(context);
        IReadOnlyList<InputFile> inputs = InputFiles.Expand(context.Line.Arguments, context.Line.Has("recursive"), context.Output.Note);
        if (inputs.Count == 0)
        {
            throw new CliException(ExitCodes.Input, "The folder has no presentation.");
        }

        bool several = inputs.Count > 1 || InputFiles.AnyFolder(context.Line.Arguments);
        Job[] jobs = Plan(context, settings, inputs, several);
        var results = new Result[jobs.Length];
        int parallel = settings.Parallel ?? 1;
        _ = Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = context.Token }, i =>
        {
            results[i] = Convert(context, settings, jobs[i], jobs.Length == 1 ? parallel : 1);
        });

        // In the order of the inputs, whichever was ready first.
        foreach (Result result in results)
        {
            if (result.Failure is { } failure)
            {
                // The diagnostic with the code of the failure says the same.
                context.Output.Record(result.Diagnostics.Where(diagnostic => diagnostic.Code.ToString() == failure.Code));
                context.Output.ReportAll(result.Diagnostics.Where(diagnostic => diagnostic.Code.ToString() != failure.Code));
                context.Output.Error(failure, jobs.Length > 1 ? result.Input : null);
            }
            else
            {
                context.Output.ReportAll(result.Diagnostics);
                foreach (string file in result.Outputs)
                {
                    context.Output.Done(result.Input + " -> " + file);
                }
            }
        }

        context.Output.Json(JsonText.Write(writer => writer.Array("results", results, result =>
        {
            writer.WriteStartObject();
            writer.WriteString("input", result.Input);
            if (result.Failure is { } failure)
            {
                writer.Error(failure);
            }
            else
            {
                writer.WriteString("format", result.Format);
                writer.Array("outputs", result.Outputs, writer.WriteStringValue);
                writer.WriteNumber("pageCount", result.PageCount);
                if (result.Export is { } export)
                {
                    writer.WritePropertyName("export");
                    export.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        })));
        return results.FirstOrDefault(static result => result.Failure is not null)?.Failure!.ExitCode ?? ExitCodes.Success;
    }

    // Finds every output before the first conversion, so that the result does not depend on which one is faster.
    private static Job[] Plan(CommandContext context, Settings settings, IReadOnlyList<InputFile> inputs, bool several)
    {
        string? output = context.Line.Get("output");
        bool isFolder = several || (output is not null && (Path.EndsInDirectorySeparator(output) || Directory.Exists(output)));
        if (several && output is null)
        {
            throw new UsageException("Several inputs need the folder of the outputs: --output <folder>.");
        }

        if (several && File.Exists(output))
        {
            throw new CliException(ExitCodes.Output, "Several inputs need a folder for the outputs, and the output is a file: " + output);
        }

        bool isZip = !isFolder && output is not null && output.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        if (settings.Format is null && (output is null || isFolder || isZip))
        {
            throw new UsageException("The format is missing: --to <format>.");
        }

        ExportFormat format = settings.Format ?? ExportFormats.FromExtension(Path.GetExtension(output!));
        if (isZip && !ExportFormatCatalog.All.Any(entry => entry.Format == format))
        {
            throw new UsageException("Only an export, such as pdf or png, can be written to a ZIP file.");
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var jobs = new Job[inputs.Count];
        for (int i = 0; i < jobs.Length; i++)
        {
            InputFile input = inputs[i];
            string name = Path.GetFileNameWithoutExtension(input.Path) + ExportFormats.GetDefaultExtension(format);
            string path = isFolder
                ? Path.Combine(output!, input.Folder.Replace('/', Path.DirectorySeparatorChar), name)
                : output ?? Path.Combine(Path.GetDirectoryName(input.Path) ?? string.Empty, name);
            jobs[i] = new Job(input.Path, path, format, isZip, output ?? input.Path, IsTaken: !used.Add(Path.GetFullPath(path)));
        }

        return jobs;
    }

    private static Result Convert(CommandContext context, Settings settings, Job job, int parallel)
    {
        string shown = InputFiles.Display(Path.GetFullPath(job.Input), job.Input);
        var sink = new CollectingDiagnosticsSink();
        try
        {
            if (job.IsTaken)
            {
                throw new CliException(ExitCodes.Output, "Another input has the same output.");
            }

            Result result = ExportFormatCatalog.All.FirstOrDefault(entry => entry.Format == job.Format) is { } export
                ? Export(context, settings, job, export, sink, parallel)
                : Save(context, settings, job, sink, parallel);
            return result with { Input = shown, Outputs = [.. result.Outputs.Select(file => InputFiles.Display(file, job.Like))], Diagnostics = sink.Diagnostics };
        }
        catch (Exception exception) when (!context.Token.IsCancellationRequested && ErrorMapper.Map(exception) is not null)
        {
            return new Result(shown, NameOf(job.Format), [], 0) { Failure = ErrorMapper.Map(exception), Diagnostics = sink.Diagnostics };
        }
    }

    private static Result Save(CommandContext context, Settings settings, Job job, CollectingDiagnosticsSink sink, int parallel)
    {
        if (settings.Exports.Count > 0)
        {
            throw new UsageException("The option " + settings.Exports.Keys.First() + " of the options file is for exports, and " + NameOf(job.Format) + " is none.");
        }

        ExportExecution execution = context.Options.ToExecution(parallel: parallel);
        bool isImage = ExportFormats.GetKind(job.Format) == ExportFormatKind.PerSlide;
        var options = new ConvertOptions
        {
            Format = job.Format,
            Slides = settings.Slides,
            IncludeHidden = settings.IncludeHidden,
            NamePattern = settings.NamePattern,
            Overwrite = context.Options.Overwrite,
            MaxDegreeOfParallelism = parallel,
            Diagnostics = sink,
            Raster = isImage ? execution.Own(new Rendering.Raster.RasterOptions()) : null,
            Rendering = isImage ? execution.Own(new Rendering.RenderOptions()) : null,
        };
        if (!isImage)
        {
            OutputGuard.Check(job.Output, context.Options.Overwrite);
        }

        using Presentation presentation = Load(context, job, sink);
        ConversionResult result = isImage
            ? OutputGuard.Named(() => Converter.Convert(presentation, job.Output, options, context.Token))
            : Converter.Convert(presentation, job.Output, options, context.Token);
        return new Result(job.Input, NameOf(job.Format), result.Outputs, result.PageCount);
    }

    private static Result Export(CommandContext context, Settings settings, Job job, ExportFormatEntry format, CollectingDiagnosticsSink sink, int parallel)
    {
        // A format with several files gets a folder, unless the user wants them in one ZIP file.
        bool oneFile = job.IsZip || !(format.MultiFile || job.Format is ExportFormat.Markdown or ExportFormat.Xaml);
        string name = Path.GetFileName(job.Output);
        if (oneFile)
        {
            OutputGuard.Check(job.Output, context.Options.Overwrite);
        }

        using AtomicOutputSet? files = oneFile ? null : OutputGuard.Open(Path.GetDirectoryName(Path.GetFullPath(job.Output))!, context.Options.Overwrite);
        ExportExecution execution = context.Options.ToExecution(sink, parallel) with
        {
            Files = files,
            BaseName = Path.GetFileNameWithoutExtension(job.Output),
            NamePattern = settings.NamePattern,
        };
        var host = new ExportHostServices(OutputGuard.For(job.Output), PasswordSource.ForExports(context.Host)) { MaxDuration = null };
        using Presentation presentation = Load(context, job, sink);
        JsonElement answer;
        try
        {
            answer = ExportOperations.ExecuteAsync(presentation, settings.ToRequest(format.Name, name, context.Options.Overwrite), host, execution, context.Token).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException exception) when (files is not null)
        {
            throw new CliException(ExitCodes.Output, ErrorMapper.Map(exception)!.Message, inner: exception);
        }

        if (answer.TryGetProperty("error", out JsonElement error))
        {
            throw Refused(error);
        }

        context.Token.ThrowIfCancellationRequested();
        files?.Commit();
        return new Result(job.Input, format.Name, files?.Targets ?? [Path.GetFullPath(job.Output)], answer.GetProperty("pageCount").GetInt32()) { Export = answer };
    }

    private static CliException Refused(JsonElement error)
    {
        string code = error.GetProperty("code").GetString()!;
        string pointer = error.GetProperty("jsonPointer").GetString()!;
        string message = error.GetProperty("message").GetString()!;
        string found = error.TryGetProperty("found", out JsonElement value) ? " Found: " + value.GetString() + "." : string.Empty;
        string hint = error.TryGetProperty("hint", out JsonElement help) ? " " + help.GetString() : string.Empty;
        return new CliException(ErrorMapper.ExitCodeOfExport(code), (pointer.Length == 0 ? string.Empty : pointer + ": ") + message + found + hint, code);
    }

    private static Presentation Load(CommandContext context, Job job, CollectingDiagnosticsSink sink)
    {
        context.Token.ThrowIfCancellationRequested();
        return InputFiles.Read(() => Presentation.Load(InputFiles.Single(job.Input), context.Options.ToLoadOptions(context.Password, sink)));
    }

    private sealed record Job(string Input, string Output, ExportFormat Format, bool IsZip, string Like, bool IsTaken);

    private sealed record Result(string Input, string Format, IReadOnlyList<string> Outputs, int PageCount)
    {
        public JsonElement? Export { get; init; }

        public Failure? Failure { get; init; }

        public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = [];
    }

    /// <summary>The options of the command line over those of the file over the defaults (spec 34 section 6.9).</summary>
    private sealed record Settings
    {
        // Members of the options file that only exports have; ExportOperations checks what is in them.
        private static readonly string[] s_exportMembers = ["layout", "slideFrame", "pdf"];

        public ExportFormat? Format { get; init; }

        public SlideSelection Slides { get; init; }

        public string? SlideText { get; init; }

        public bool IncludeHidden { get; init; }

        public string NamePattern { get; init; } = ConvertOptions.DefaultNamePattern;

        public int? Parallel { get; init; }

        public IReadOnlyDictionary<string, JsonElement> Exports { get; init; } = new Dictionary<string, JsonElement>();

        public static Settings Read(CommandContext context)
        {
            ParsedCommandLine line = context.Line;
            JsonElement? file = line.Get("options") is { } path ? OptionsFile.Read(path, OptionsFile.ConvertOptions) : null;
            string? slides = line.Get("slides") ?? Member("slides")?.GetString();
            string pattern = line.Get("name-pattern") ?? Member("namePattern")?.GetString() ?? ConvertOptions.DefaultNamePattern;
            try
            {
                OutputNaming.Validate(pattern);
            }
            catch (ArgumentException exception)
            {
                throw new UsageException(exception.Message);
            }

            return new Settings
            {
                Format = (line.Get("to") ?? Member("format")?.GetString()) is { } format ? FindFormat(format) : null,
                Slides = ReadSlides(slides),
                SlideText = slides,
                IncludeHidden = line.Has("include-hidden") || Member("includeHidden")?.GetBoolean() == true,
                NamePattern = pattern,
                Parallel = line.GetNumber("parallel", 1, 256) ?? Member("parallel")?.GetInt32(),
                Exports = s_exportMembers.Where(name => Member(name) is not null).ToDictionary(static name => name, name => Member(name)!.Value),
            };

            JsonElement? Member(string name)
            {
                return file is { } options && options.TryGetProperty(name, out JsonElement value) ? value : null;
            }
        }

        public JsonElement ToRequest(string format, string target, bool overwrite)
        {
            using var document = JsonDocument.Parse(JsonText.Write(writer =>
            {
                writer.WriteString("format", format);
                writer.Optional("slides", SlideText);
                writer.WriteBoolean("includeHidden", IncludeHidden);
                foreach ((string name, JsonElement value) in Exports)
                {
                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                }

                writer.WriteStartObject("output");
                writer.WriteString("target", target);
                writer.WriteBoolean("overwrite", overwrite);
                writer.WriteEndObject();
            }));
            return document.RootElement.Clone();
        }
    }

    /// <summary>Reads a list of slides.</summary>
    /// <exception cref="UsageException">It is not one.</exception>
    internal static SlideSelection ReadSlides(string? text)
    {
        try
        {
            return text is null ? SlideSelection.All : SlideSelection.Parse(text);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            throw new UsageException("The value of --slides is a list of numbers and ranges, such as 1-3,5,8-.");
        }
    }
}
