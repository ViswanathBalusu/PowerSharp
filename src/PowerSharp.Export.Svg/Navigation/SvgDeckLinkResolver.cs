// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg.Navigation;

/// <summary>The jumps of a slide show that a link can name.</summary>
internal enum SvgJump
{
    NextPage,
    PreviousPage,
    FirstPage,
    LastPage,
    EndShow,
}

/// <summary>
/// Gives the <c>href</c> of a link that stays inside the presentation (spec 29 FR-SVG-082): in a deck export the file of the target page, relative to the file of the page that holds the link; in a
/// single-slide export nothing, with <c>PS2908</c>. The result goes to <see cref="SvgLinkWriter.WriteUri"/>.
/// </summary>
/// <remarks>
/// A deck has no page before the first, after the last or for the end of a show: those jumps lead nowhere and give nothing, without a diagnostic. A slide that the export leaves out is dropped and
/// reported when the scene is built (<c>PS2406</c>).
/// </remarks>
internal sealed class SvgDeckLinkResolver
{
    private readonly IReadOnlyList<string>? _files;
    private readonly DiagnosticsReporter? _reporter;

    /// <summary>Creates a resolver.</summary>
    /// <param name="files">The names of the files of a deck export in page order, or <see langword="null"/> for a single-slide export.</param>
    /// <param name="reporter">Reports <c>PS2908</c>.</param>
    public SvgDeckLinkResolver(IReadOnlyList<string>? files, DiagnosticsReporter? reporter = null)
    {
        _files = files;
        _reporter = reporter;
    }

    /// <summary>Resolves a link to a slide.</summary>
    /// <param name="target">The page of the output that the link jumps to, from 0.</param>
    /// <param name="current">The page that holds the link, from 0.</param>
    /// <param name="elementRef">The ref of the element that holds the link, or <see langword="null"/>.</param>
    /// <returns>The relative reference, or <see langword="null"/> for no link.</returns>
    public string? ResolvePage(int target, int current, string? elementRef = null)
    {
        if (_files is null)
        {
            Report(elementRef);
            return null;
        }

        return target >= 0 && target < _files.Count && current >= 0 && current < _files.Count ? Relative(_files[current], _files[target]) : null;
    }

    /// <summary>Resolves a jump of a slide show.</summary>
    /// <param name="jump">The jump.</param>
    /// <param name="current">The page that holds the link, from 0.</param>
    /// <param name="elementRef">The ref of the element that holds the link, or <see langword="null"/>.</param>
    /// <returns>The relative reference, or <see langword="null"/> for no link.</returns>
    public string? ResolveJump(SvgJump jump, int current, string? elementRef = null)
    {
        int target = jump switch
        {
            SvgJump.NextPage => current + 1,
            SvgJump.PreviousPage => current - 1,
            SvgJump.FirstPage => 0,
            SvgJump.LastPage => (_files?.Count ?? 0) - 1,
            SvgJump.EndShow => -1,
            _ => throw new ArgumentOutOfRangeException(nameof(jump), jump, "The jump is not defined."),
        };
        return ResolvePage(target, current, elementRef);
    }

    // The names of the files are paths with '/'; every segment is percent-encoded, so that no name reads as a scheme, a query or a fragment.
    private static string Relative(string from, string to)
    {
        string[] source = from.Split('/');
        string[] target = to.Split('/');
        int common = 0;
        while (common < source.Length - 1 && common < target.Length - 1 && string.Equals(source[common], target[common], StringComparison.Ordinal))
        {
            common++;
        }

        return string.Concat(Enumerable.Repeat("../", source.Length - 1 - common)) + string.Join('/', target.Skip(common).Select(Uri.EscapeDataString));
    }

    private void Report(string? elementRef)
    {
        if (_reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.SlideLinkOrNavigationActionDropped))
        {
            reporter.Report(DiagnosticDescriptors.SlideLinkOrNavigationActionDropped, deduplicationKey: elementRef ?? "link", elementRef: elementRef);
        }
    }
}
