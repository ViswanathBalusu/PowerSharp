// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.Binding;

/// <summary>A path of the template that has no value in the data (FR-ENH-049).</summary>
/// <param name="Path">The path as the template writes it.</param>
/// <param name="Ref">The ref of the shape of the bound deck that uses it. The shape can be gone when it had nothing else to show.</param>
public sealed record UnresolvedBinding(string Path, string Ref);

/// <summary>What <see cref="TemplateBinding.Bind"/> made (FR-ENH-049).</summary>
public sealed class BindResult
{
    internal BindResult(Presentation presentation, BindingReport report)
    {
        Presentation = presentation;
        UnresolvedPaths = report.Unresolved;
        CreatedSlides = report.CreatedSlides;
        RemovedSlides = report.RemovedSlides;
        OverflowedShapes = report.OverflowedShapes;
        IsOverflowMeasured = report.IsOverflowMeasured;
    }

    /// <summary>Gets the bound deck: a copy of the template, which the caller disposes, or with <see cref="BindOptions.InPlace"/> the template itself.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the paths without a value, each once for a shape.</summary>
    public IReadOnlyList<UnresolvedBinding> UnresolvedPaths { get; }

    /// <summary>Gets the refs of the slides that were made for the items of <c>bind:each=path</c>, in their order.</summary>
    public IReadOnlyList<ElementRef> CreatedSlides { get; }

    /// <summary>Gets the refs that the slides had in the template that are gone: repeated slides, which their copies replace, and slides whose condition is false.</summary>
    public IReadOnlyList<ElementRef> RemovedSlides { get; }

    /// <summary>Gets the refs of the shapes whose new text does not fit. Empty when <see cref="IsOverflowMeasured"/> is <see langword="false"/>.</summary>
    public IReadOnlyList<ElementRef> OverflowedShapes { get; }

    /// <summary>
    /// Gets whether the texts were measured. That needs a text fit service in <see cref="BindOptions.Layout"/>; without one nothing is known about overflow. The cells of tables are never
    /// measured, because their rows grow with the text.
    /// </summary>
    public bool IsOverflowMeasured { get; }
}

/// <summary>What one run of the binder did.</summary>
/// <param name="CreatedSlides">The new slides.</param>
/// <param name="RemovedSlides">The slides that are gone.</param>
/// <param name="ChangedShapes">The shapes that changed on slides that stay.</param>
/// <param name="RemovedShapes">The shapes that are gone from slides that stay.</param>
/// <param name="Unresolved">The paths without a value.</param>
/// <param name="OverflowedShapes">The shapes whose text does not fit.</param>
/// <param name="IsOverflowMeasured">Whether that was measured.</param>
internal sealed record BindingReport(
    IReadOnlyList<ElementRef> CreatedSlides,
    IReadOnlyList<ElementRef> RemovedSlides,
    IReadOnlyList<ElementRef> ChangedShapes,
    IReadOnlyList<ElementRef> RemovedShapes,
    IReadOnlyList<UnresolvedBinding> Unresolved,
    IReadOnlyList<ElementRef> OverflowedShapes,
    bool IsOverflowMeasured);
