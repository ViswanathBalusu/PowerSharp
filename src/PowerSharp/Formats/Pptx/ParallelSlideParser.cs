// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Parses the slide parts of a load on worker threads (FR-PPTX-034, <see cref="LoadOptions.MaxDegreeOfParallelism"/>): each slide and notes slide is decompressed, checked and split into its nodes ahead of the load, and the
/// load makes the model from the parsed parts in the order of the slides.
/// </summary>
/// <remarks>
/// The mappers stay on the thread of the load, because what they make depends on what was made before: identifiers, the order of diagnostics, the budgets and the registration of shared images. So the model, the diagnostics and
/// a failure are those of a sequential load by construction. A part in which a worker finds anything unusual is read again by the load (<see cref="XmlPartReadAhead"/>).
/// </remarks>
internal static class ParallelSlideParser
{
    /// <summary>Gets how many threads parse beside the one of the load.</summary>
    /// <param name="options">The options of the load.</param>
    /// <returns>The number; 0 for a sequential load, which is every load where threads are not supported (browser-wasm).</returns>
    public static int CountWorkers(LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ParallelismPolicy.EffectiveDegree(options.MaxDegreeOfParallelism) - 1;
    }

    /// <summary>Starts to parse the slides and their notes.</summary>
    /// <param name="context">The read context of the load, with a name table for several threads.</param>
    /// <param name="slides">The parts of the slides in the order of the presentation.</param>
    /// <param name="workers">The number of threads (<see cref="CountWorkers"/>).</param>
    /// <param name="packageScope">The operation that the streams of the package run in.</param>
    /// <returns>The work, which the caller disposes when the slides are read, or <see langword="null"/> when there is nothing to do in parallel.</returns>
    public static XmlPartReadAhead? Start(PptxReadContext context, IReadOnlyList<PartGraphNode> slides, int workers, OperationScope packageScope)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(packageScope);
        if (workers < 1 || slides.Count < 2)
        {
            return null;
        }

        // The load reads all slides first and then their notes.
        var parts = new List<OpcPart>(slides.Count * 2);
        foreach (PartGraphNode slide in slides)
        {
            parts.Add(slide.Part);
        }

        foreach (PartGraphNode slide in slides)
        {
            if (CommonSlideDataMapper.FindRelated(slide, PartKind.NotesSlide) is { } notes)
            {
                parts.Add(notes.Part);
            }
        }

        return context.ReadAhead(parts, workers, packageScope);
    }
}
