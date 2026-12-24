// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;
using PowerSharp.Diffing;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Cli.Commands;

/// <summary><c>diff</c> (FR-ENH-004, FR-ENH-009): what changed between two presentations, as a summary, JSON or a JSON Patch, and as an image of each changed slide.</summary>
internal static class DiffCommand
{
    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "diff",
        "Show what changed between two presentations.",
        "<before> <after> [--json | --patch | --markdown] [--visual folder] [--threshold number]",
        2,
        2,
        [
            new("patch", "Write the RFC 6902 JSON Patch from the view of the first deck to that of the second."),
            new("markdown", "Write the summary in Markdown. This is the default."),
            new("visual", "Write an image of each changed slide, before and after side by side, to this folder.", "folder"),
            new("threshold", "How similar slides and shapes without a common ID have to be to be the same, from 0 to 1. Default: 0.8.", "number"),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        if (new[] { context.Options.Json, context.Line.Has("patch"), context.Line.Has("markdown") }.Count(static chosen => chosen) > 1)
        {
            throw new UsageException("Only one of the options --json, --patch and --markdown can be used.");
        }

        var options = new DiffOptions { SimilarityThreshold = context.Line.GetDecimal("threshold", 0, 1) ?? DiffOptions.DefaultSimilarityThreshold, Diagnostics = context.Output };
        string? folder = context.Line.Get("visual");
        if (folder is not null && File.Exists(folder))
        {
            throw new CliException(ExitCodes.Output, "The output is a file, and --visual writes to a folder: " + folder);
        }

        string first = InputFiles.Single(context.Line.Arguments[0]);
        string second = InputFiles.Single(context.Line.Arguments[1]);
        using Presentation before = context.Load(first);
        using Presentation after = context.Load(second);
        DeckDiff diff = Presentation.Diff(before, after, options);
        context.Token.ThrowIfCancellationRequested();
        if (folder is not null)
        {
            Render(context, diff, before, after, folder);
        }

        if (context.Options.Json)
        {
            context.Output.Json(diff.ToJson());
        }
        else if (context.Line.Has("patch"))
        {
            context.Output.Text(diff.ToJsonPatch(View(before), View(after)));
        }
        else
        {
            context.Output.Text(diff.ToMarkdown());
        }

        return diff.IsEmpty ? ExitCodes.Success : ExitCodes.Findings;
    }

    private static DeckView View(Presentation presentation)
    {
        return presentation.Describe(new DescribeOptions(DetailLevel.Full, IncludeHidden: true));
    }

    // The names have the order of the diff, because a removed slide has no number in the second deck.
    private static void Render(CommandContext context, DeckDiff diff, Presentation before, Presentation after, string folder)
    {
        using AtomicOutputSet files = OutputGuard.Open(Path.GetFullPath(folder), context.Options.Overwrite);
        int count = 0;
        foreach (VisionImage image in diff.RenderVisualDiff(before, after, null, context.Token))
        {
            using Stream stream = files.CreateFile(string.Create(CultureInfo.InvariantCulture, $"diff-{++count:0000}.png"), image.MediaType);
            stream.Write(image.Data.Span);
        }

        files.Commit();
    }
}
