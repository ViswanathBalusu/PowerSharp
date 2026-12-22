// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>What an import of slides did (spec 07 section 6.7 step 8, FR-DOM-287).</summary>
public sealed class ImportResult
{
    internal ImportResult(IReadOnlyList<Slide> slides, LayoutResolver layouts, IReadOnlyList<Diagnostic> warnings)
    {
        Slides = slides;
        ReusedMasters = [.. layouts.ReusedMasters];
        CopiedMasters = [.. layouts.CopiedMasters];
        ReusedLayouts = [.. layouts.ReusedLayouts];
        CopiedLayouts = [.. layouts.CopiedLayouts];
        Warnings = warnings;
    }

    /// <summary>Gets the created slides, in the order of the slides that were asked for.</summary>
    public IReadOnlyList<Slide> Slides { get; }

    /// <summary>Gets the masters of the target that created slides are based on and that were there before.</summary>
    public IReadOnlyList<SlideMaster> ReusedMasters { get; }

    /// <summary>Gets the masters that were copied from the source.</summary>
    public IReadOnlyList<SlideMaster> CopiedMasters { get; }

    /// <summary>Gets the layouts of the target that created slides are based on and that were there before.</summary>
    public IReadOnlyList<SlideLayout> ReusedLayouts { get; }

    /// <summary>Gets the layouts that were copied from the source.</summary>
    public IReadOnlyList<SlideLayout> CopiedLayouts { get; }

    /// <summary>Gets the warnings, such as links that lead to slides outside the import (<c>PS0717</c>) and macros that were not copied (<c>PS0718</c>).</summary>
    public IReadOnlyList<Diagnostic> Warnings { get; }
}
