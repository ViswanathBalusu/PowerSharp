// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Visual;

namespace PowerSharp.VisualTool;

/// <summary>Failing pages that probably have one cause (T36.26.03, FR-TST-151).</summary>
/// <param name="Pages">The pages, the worst first.</param>
/// <param name="Cause">What they have in common, or <see langword="null"/> for a page that stands alone.</param>
internal sealed record Cluster(IReadOnlyList<PageResult> Pages, string? Cause)
{
    /// <summary>How much the places of the differences of two pages have to agree (<see cref="DifferenceSignature.SimilarityTo"/>).</summary>
    public const double LeastSimilarity = 0.8;

    /// <summary>
    /// Groups pages. Two pages belong together when they fail with the same message, when the same element of the same file is under their differences, or when they differ in the same places.
    /// The first page of a cluster is the one that the others are compared with, so that a chain of pages that each differ a little does not join everything.
    /// </summary>
    /// <param name="pages">The pages, the worst first.</param>
    /// <returns>The clusters in the order of their first pages.</returns>
    public static IReadOnlyList<Cluster> Create(IEnumerable<PageResult> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        List<(List<PageResult> Pages, SortedSet<string> Causes)> clusters = [];
        foreach (PageResult page in pages)
        {
            string? cause = null;
            foreach ((List<PageResult> members, SortedSet<string> causes) in clusters)
            {
                if ((cause = FindCause(members[0], page)) is not null)
                {
                    members.Add(page);
                    _ = causes.Add(cause);
                    break;
                }
            }

            if (cause is null)
            {
                clusters.Add(([page], new SortedSet<string>(StringComparer.Ordinal)));
            }
        }

        return [.. clusters.Select(static cluster => new Cluster(cluster.Pages, cluster.Causes.Count == 0 ? null : string.Join("; ", cluster.Causes)))];
    }

    private static string? FindCause(PageResult first, PageResult other)
    {
        if (Problem(first) is { } problem)
        {
            return problem == Problem(other) ? "the same message: " + problem : null;
        }

        if (first.Difference is not { } a || other.Difference is not { } b)
        {
            return null;
        }

        // A ref names an element of one file only.
        if (VisualPage.Parse(first.Page).Corpus == VisualPage.Parse(other.Page).Corpus && a.Elements.FirstOrDefault(b.Elements.Contains) is { } element)
        {
            return "the same element: " + element;
        }

        return a.SimilarityTo(b) >= LeastSimilarity ? "the same places of the page" : null;
    }

    // Why a page has no metrics: it was not drawn, or it has another size than its baseline.
    private static string? Problem(PageResult page)
    {
        return page.Message ?? page.Baselines.FirstOrDefault(static baseline => baseline is { Failed: true, Metrics: null })?.Message;
    }
}
