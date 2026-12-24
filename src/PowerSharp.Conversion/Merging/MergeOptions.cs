// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Conversion;

/// <summary>Which design the slides of a merge have (spec 34 section 4.3, FR-LOW-041).</summary>
public enum MergeFormatting
{
    /// <summary>Slides keep the look of their source: its masters, layouts and themes come along unless the result has equal ones.</summary>
    KeepSourceFormatting = 0,

    /// <summary>Slides take the design of the first source.</summary>
    UseFirstDesign = 1,

    /// <summary>Slides take the design of <see cref="MergeOptions.TemplatePath"/>. The slides of the template itself are not in the result.</summary>
    UseTemplate = 2,
}

/// <summary>How presentations are merged (spec 34 section 3.2).</summary>
public sealed record MergeOptions
{
    /// <summary>Gets which design the slides have.</summary>
    public MergeFormatting Formatting { get; init; } = MergeFormatting.KeepSourceFormatting;

    /// <summary>Gets the path of the template of <see cref="MergeFormatting.UseTemplate"/>, or <see langword="null"/>.</summary>
    public string? TemplatePath { get; init; }

    /// <summary>
    /// Gets a value indicating whether each source becomes a section of the result (FR-LOW-043). By default the sections of the sources are made again; the slides of a source without
    /// sections then get a section with the name <c>Default Section</c> when another source has some.
    /// </summary>
    public bool SectionPerSource { get; init; }

    /// <summary>Gets a value indicating whether the notes come along, those of the first source included (FR-LOW-044).</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets a value indicating whether the comments come along, those of the first source included (FR-LOW-044).</summary>
    public bool IncludeComments { get; init; } = true;

    /// <summary>Gets how the content of a source is scaled whose slides have another size than those of the result (FR-LOW-042).</summary>
    public SlideSizeScaling Scaling { get; init; } = SlideSizeScaling.EnsureFit;

    /// <summary>Gets the format of the result, or <see langword="null"/> for the one of the extension of the output and PPTX for a stream (FR-LOW-045).</summary>
    public ExportFormat? OutputFormat { get; init; }

    /// <summary>Gets the options of loading the sources and the template, or <see langword="null"/> for the defaults. A source with a password of its own does not use the one here.</summary>
    public LoadOptions? Load { get; init; }

    /// <summary>Gets the options of writing the result, or <see langword="null"/> for the defaults. Its diagnostics sink also receives the warnings of the merge.</summary>
    public ConvertOptions? Output { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option has a value that it cannot have, or options contradict each other.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Formatting))
        {
            throw new ArgumentOutOfRangeException(nameof(Formatting), Formatting, "The formatting is not defined.");
        }

        if (!Enum.IsDefined(Scaling))
        {
            throw new ArgumentOutOfRangeException(nameof(Scaling), Scaling, "The scaling is not defined.");
        }

        if (OutputFormat is { } format && !Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(OutputFormat), format, "The format is not defined.");
        }

        if (Formatting == MergeFormatting.UseTemplate && string.IsNullOrEmpty(TemplatePath))
        {
            throw new ArgumentException("MergeFormatting.UseTemplate needs MergeOptions.TemplatePath.", nameof(TemplatePath));
        }

        if (Formatting != MergeFormatting.UseTemplate && TemplatePath is not null)
        {
            throw new ArgumentException("MergeOptions.TemplatePath is for MergeFormatting.UseTemplate only.", nameof(TemplatePath));
        }

        if (OutputFormat is { } own && Output?.Format is { } other && own != other)
        {
            throw new ArgumentException("MergeOptions.OutputFormat and the format of MergeOptions.Output are not the same.", nameof(OutputFormat));
        }

        Load?.Validate();
        Output?.Validate();
    }
}
