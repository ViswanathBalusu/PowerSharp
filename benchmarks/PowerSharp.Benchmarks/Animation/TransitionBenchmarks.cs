// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Graphics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Benchmarks.Animation;

/// <summary>The composition of transitions and the catalog of presets against NFR-ANI-005 and 006 (T20.29.03).</summary>
public static class TransitionBenchmarks
{
    /// <summary>Composes the frame in the middle of each kind with its usual options between two pages of 50 shapes.</summary>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>A result for each kind.</returns>
    public static IReadOnlyList<BudgetResult> Compose(int runs = 30)
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(0);
        using var session = RenderSession.Create(deck);
        DisplayList page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList;
        var results = new List<BudgetResult>();
        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)))
        {
            deck.Slides[0].GetOrCreateTransition().Set(kind);
            EffectiveTransition transition = deck.Slides[0].GetEffectiveTransition();
            (double time, long bytes) = BudgetResult.Best(runs, () => page, target => TransitionComposer.Compose(transition, 0.5, target, target), dispose: false);
            bool isExact = TransitionComposer.GetFidelity(kind) == TransitionFidelity.Exact;
            results.Add(new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-ANI-005 compose {kind}"), time, bytes, isExact ? 1 : 5, 0));
        }

        return results;
    }

    /// <summary>Reads the whole preset catalog, which happens once in a process: a result says what is left to do when another caller was first.</summary>
    /// <returns>The result.</returns>
    public static BudgetResult InitializeCatalog()
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int templates = EffectPresets.All.Count(static preset => preset.Template is not null);
        double time = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-ANI-006 catalog of {templates} templates"), time, bytes, 1, 1024 * 1024);
    }
}
