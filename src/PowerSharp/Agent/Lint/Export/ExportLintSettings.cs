// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// What the rules of an export profile know of a request beyond the profile. Without a request the defaults of the exporters hold: every slide that is not hidden is exported.
/// </summary>
internal sealed class ExportLintSettings
{
    /// <summary>Gets the settings of a lint run that knows only its profile.</summary>
    public static ExportLintSettings Default { get; } = new();

    /// <summary>Gets the selected slides, hidden ones included, or <see langword="null"/> for all.</summary>
    public IReadOnlySet<Slide>? Slides { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are exported.</summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Gets a value indicating whether the data of OLE objects is asked for in the file.</summary>
    public bool EmbedsObjects { get; init; }

    /// <summary>Gets the language that the request gives the file, or <see langword="null"/>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the title that the request gives the file, or <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the options of the exporter, or <see langword="null"/> for its defaults. A rule of an exporter asks for its own type.</summary>
    public object? Options { get; init; }

    /// <summary>Gets the pixels per inch above which the export makes pictures smaller: 0 when it never does, or <see langword="null"/> for the threshold of the rule.</summary>
    public double? SufficientResolution { get; init; }

    /// <summary>Gets the greatest size of a media file that a page embeds, or <see langword="null"/> for the threshold of the rule.</summary>
    public long? MaxEmbeddedMediaBytes { get; init; }

    /// <summary>Gets a value indicating whether the export has a folder for media files, so that a page does not have to hold them.</summary>
    public bool HasMediaFiles { get; init; }

    /// <summary>Gets what the flavor of the Markdown file cannot express. The flavor of the default writes everything but formulas.</summary>
    public MarkdownConstructs MissingConstructs { get; init; } = MarkdownConstructs.Math;

    /// <summary>Gets a value indicating whether the rules that write the slides to nowhere and count what became pixels are skipped, because the export itself follows and reports the same.</summary>
    public bool SkipsTrials { get; init; }

    /// <summary>Gets the settings of a run.</summary>
    public static ExportLintSettings Of(LintContext context)
    {
        return context.Options.Export ?? Default;
    }

    /// <summary>Tells whether the selection has a slide, hidden or not.</summary>
    public bool Selects(Slide slide)
    {
        return Slides?.Contains(slide) != false;
    }

    /// <summary>Tells whether a slide is exported.</summary>
    public bool Exports(Slide slide)
    {
        return Selects(slide) && (IncludeHidden || !slide.Hidden);
    }

    /// <summary>Gets the slides that are exported, in their order.</summary>
    public IEnumerable<Slide> ExportedSlides(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            if (Exports(slide))
            {
                yield return slide;
            }
        }
    }
}

/// <summary>What a text can have that some Markdown flavors cannot express (spec 30 section 6.11).</summary>
[Flags]
internal enum MarkdownConstructs
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Tables.</summary>
    Tables = 1,

    /// <summary>Text that is struck through.</summary>
    Strikethrough = 2,

    /// <summary>Formulas.</summary>
    Math = 4,

    /// <summary>Superscripts and subscripts.</summary>
    Superscript = 8,
}
