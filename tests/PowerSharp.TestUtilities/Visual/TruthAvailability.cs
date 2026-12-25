// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// How many pages of a run have a picture of PowerPoint (FR-TST-175, T36.15.04). Without the reference runner, or without the corpus store, a page is compared with its
/// regression baseline only. That is no failure, but the results say so with <see cref="Note"/>, so that nobody takes the run for a comparison with PowerPoint.
/// </summary>
/// <param name="Platform">The platform of PowerPoint that the run compares with.</param>
/// <param name="Pages">The number of pages.</param>
/// <param name="Available">The pages whose picture can be read.</param>
/// <param name="NeverRendered">The pages that PowerPoint never rendered on any platform.</param>
/// <param name="OtherPlatform">The pages that have only a picture of another platform.</param>
/// <param name="NotFetched">The pages whose picture is neither in the cache nor in the store.</param>
public sealed record TruthAvailability(string Platform, int Pages, int Available, int NeverRendered, int OtherPlatform, int NotFetched)
{
    /// <summary>Gets a value that tells whether every page can be compared with PowerPoint.</summary>
    public bool IsComplete => Available == Pages;

    /// <summary>Gets the note for the results, or <see langword="null"/> when every page can be compared.</summary>
    public string? Note
    {
        get
        {
            if (IsComplete)
            {
                return null;
            }

            CultureInfo invariant = CultureInfo.InvariantCulture;
            List<string> reasons = [];
            if (NeverRendered > 0)
            {
                reasons.Add(string.Create(invariant, $"{NeverRendered} have no picture of PowerPoint"));
            }

            if (OtherPlatform > 0)
            {
                reasons.Add(string.Create(invariant, $"{OtherPlatform} have one of another platform only"));
            }

            if (NotFetched > 0)
            {
                reasons.Add(string.Create(invariant, $"{NotFetched} have one that is neither in the cache nor in the store"));
            }

            return string.Create(invariant, $"truth skipped: {Pages - Available} of {Pages} pages were not compared with PowerPoint ({Platform}): {string.Join(", ", reasons)}.");
        }
    }

    /// <summary>Counts the pages.</summary>
    /// <param name="baselines">The baselines.</param>
    /// <param name="pages">The pages of the run.</param>
    /// <param name="platform">The platform to compare with.</param>
    /// <returns>The counts.</returns>
    public static TruthAvailability Create(BaselineStore baselines, IEnumerable<VisualPage> pages, string platform = ReferenceProvenance.Windows)
    {
        ArgumentNullException.ThrowIfNull(baselines);
        ArgumentNullException.ThrowIfNull(pages);
        int all = 0;
        int available = 0;
        int never = 0;
        int other = 0;
        int missing = 0;
        foreach (VisualPage page in pages)
        {
            all++;
            if (baselines.Find(page, platform).Truth is { } truth)
            {
                _ = baselines.HasImage(truth) ? available++ : missing++;
            }
            else
            {
                _ = ReferenceProvenance.Platforms.Any(name => baselines.Find(page, name).Truth is not null) ? other++ : never++;
            }
        }

        return new TruthAvailability(platform, all, available, never, other, missing);
    }
}
