// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Cli.Output;
using PowerSharp.Conversion;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Cli.Commands;

/// <summary><c>merge</c> (FR-LOW-153): the slides of several presentations in one through <see cref="PresentationMerger"/>.</summary>
internal static class MergeCommand
{
    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "merge",
        "Put the slides of several presentations into one.",
        "<inputs> -o output [--section-per-source] [--formatting mode]",
        1,
        PresentationMerger.MaxMergeSources,
        [
            new("output", "The presentation to write.", "path", 'o'),
            new("section-per-source", "Make a section for each input."),
            new("formatting", "keep-source (default), first-design or template.", "mode"),
            new("template", "The presentation whose design --formatting template uses.", "file"),
            new("scaling", "How slides of another size are fitted: ensure-fit (default), maximize or none.", "mode"),
            new("no-notes", "Leave out the notes."),
            new("no-comments", "Leave out the comments."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        var output = DocumentOutput.Of(context.Line.Require("output"), context.Options.Overwrite);
        MergeFormatting? formatting = context.Line.GetChoice(
            "formatting",
            ("keep-source", MergeFormatting.KeepSourceFormatting),
            ("first-design", MergeFormatting.UseFirstDesign),
            ("template", MergeFormatting.UseTemplate));
        string? template = context.Line.Get("template");
        if ((formatting == MergeFormatting.UseTemplate) != (template is not null))
        {
            throw new UsageException("The options '--formatting template' and --template go together.");
        }

        string[] inputs = [.. context.Line.Arguments.Select(InputFiles.Single)];
        if (template is not null)
        {
            _ = InputFiles.Single(template);
        }

        foreach (string input in template is null ? inputs : [.. inputs, template])
        {
            // The merger opens them later, when an error could be one of the output as well.
            _ = InputFiles.Read(() =>
            {
                using FileStream stream = File.OpenRead(input);
                return true;
            });
        }

        // An input can be the output too, and is replaced while it is open.
        LoadOptions load = context.Options.ToLoadOptions(context.Password, context.Output) with
        {
            SourceAccess = File.Exists(output.Path) ? SourceAccess.LoadIntoMemory : SourceAccess.KeepOpen,
        };
        var options = new MergeOptions
        {
            Formatting = formatting ?? MergeFormatting.KeepSourceFormatting,
            TemplatePath = template,
            SectionPerSource = context.Line.Has("section-per-source"),
            IncludeNotes = !context.Line.Has("no-notes"),
            IncludeComments = !context.Line.Has("no-comments"),
            Scaling = context.Line.GetChoice(
                "scaling", ("ensure-fit", SlideSizeScaling.EnsureFit), ("maximize", SlideSizeScaling.Maximize), ("none", SlideSizeScaling.DoNotScale)) ?? new MergeOptions().Scaling,
            Load = load,
            Output = new ConvertOptions { Format = output.Format, Overwrite = context.Options.Overwrite, Diagnostics = context.Output },
        };
        MergeResult result = PresentationMerger.Merge(inputs, output.Path, options, context.Token);
        foreach (MergeSourceResult source in result.Sources)
        {
            context.Output.Done(string.Create(
                CultureInfo.InvariantCulture,
                $"{source.Name}: {source.SlideCount} slides, {source.CopiedMasters} masters and {source.CopiedLayouts} layouts copied{(source.IsScaled ? ", scaled" : string.Empty)}"));
        }

        context.Output.Done(string.Create(CultureInfo.InvariantCulture, $"{result.Sources.Sum(static source => source.SlideCount)} slides -> ") + output.Display());
        context.Output.Json(JsonText.Write(writer =>
        {
            writer.WriteString("output", output.Display());
            writer.WriteNumber("slideCount", result.Sources.Sum(static source => source.SlideCount));
            writer.Array("sources", result.Sources, source =>
            {
                writer.WriteStartObject();
                writer.WriteString("name", source.Name);
                writer.WriteNumber("slideCount", source.SlideCount);
                writer.WriteNumber("reusedMasters", source.ReusedMasters);
                writer.WriteNumber("copiedMasters", source.CopiedMasters);
                writer.WriteNumber("reusedLayouts", source.ReusedLayouts);
                writer.WriteNumber("copiedLayouts", source.CopiedLayouts);
                writer.WriteBoolean("isScaled", source.IsScaled);
                writer.WriteEndObject();
            });
        }));
        return ExitCodes.Success;
    }
}
