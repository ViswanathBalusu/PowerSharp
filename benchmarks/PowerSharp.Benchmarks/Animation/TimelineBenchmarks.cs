// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Benchmarks.DocumentModel;

namespace PowerSharp.Benchmarks.Animation;

/// <summary>The timeline engine against NFR-ANI-003 and 004 (T20.29.02).</summary>
public static class TimelineBenchmarks
{
    private const int Positions = 64;

    /// <summary>Compiles the timeline of the slide.</summary>
    /// <param name="effects">The number of effects; 200 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Compile(int effects = 200, int runs = 30)
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(effects);
        (double time, long bytes) = BudgetResult.Best(runs, () => deck.Slides[0], static slide => SlideTimeline.Compile(slide), dispose: false);
        return new BudgetResult("NFR-ANI-003 compile timeline", time, bytes, 5, 0);
    }

    /// <summary>Evaluates positions all over the slide; the result is that of one position. The bytes are what is allocated and not kept by the returned state.</summary>
    /// <param name="effects">The number of effects; 200 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Evaluate(int effects = 200, int runs = 30)
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(effects);
        var timeline = SlideTimeline.Compile(deck.Slides[0]);
        var states = new SlideAnimationState?[Positions];
        void Run(SlideTimeline target)
        {
            for (int i = 0; i < Positions; i++)
            {
                states[i] = target.Evaluate(new TimelinePosition(target.ClickCount * i / Positions, TimeSpan.FromMilliseconds(i * 37 % 900)));
            }
        }

        (double time, long bytes) = BudgetResult.Best(runs, () => timeline, Run);
        Array.Clear(states);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        Run(timeline);
        long kept = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(states);
        return new BudgetResult("NFR-ANI-003 evaluate position", time / Positions, Math.Max(bytes - kept, 0) / Positions, 0.2, 16 * 1024);
    }

    /// <summary>Enumerates the states of 30 seconds at 30 frames per second.</summary>
    /// <param name="effects">The number of effects; 50 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <param name="frames">The number of frames; 900 in the budget.</param>
    /// <returns>The result.</returns>
    /// <exception cref="InvalidOperationException">The slide is shorter than the frames.</exception>
    public static BudgetResult Enumerate(int effects = 50, int runs = 10, int frames = 900)
    {
        using Presentation deck = AnimationBenchmarkDeck.Create(effects);
        var timeline = SlideTimeline.Compile(deck.Slides[0]);
        var options = new FrameEnumerationOptions { FramesPerSecond = 30, Advance = AdvancePolicy.ClickAfterDelay, ClickDelay = TimeSpan.FromSeconds(3) };
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => timeline,
            target =>
            {
                int count = target.EnumerateFrames(options).Take(frames).Count();
                if (count != frames)
                {
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The slide is over after {count} of {frames} frames."));
                }
            });
        return new BudgetResult("NFR-ANI-004 enumerate 30 s", time, bytes, 50, 0);
    }
}
