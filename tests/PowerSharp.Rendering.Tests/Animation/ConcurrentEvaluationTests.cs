// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Benchmarks.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>A compiled timeline may be evaluated by several threads at the same time (T20.29.04, NFR-ANI-008).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-ANI-008")]
public sealed class ConcurrentEvaluationTests
{
    private const int Threads = 8;

    [TestMethod]
    [Timeout(60_000)]
    public void Evaluate_OnEightThreads_GivesWhatOneThreadGets()
    {
        using Presentation presentation = AnimationBenchmarkDeck.Create(60);
        Slide slide = presentation.Slides[0];

        // The expected states come from another timeline, so that the threads meet one that nobody has used yet.
        var reference = SlideTimeline.Compile(slide);
        var random = new Random(20);
        TimelinePosition[] positions = [.. Enumerable.Range(0, 200).Select(_ => new TimelinePosition(random.Next(reference.ClickCount + 1), TimeSpan.FromMilliseconds(random.Next(4000))))];
        string[] expected = [.. positions.Select(position => StateSnapshotWriter.Write(reference.Evaluate(position)))];
        Assert.IsGreaterThan(100, expected.Distinct().Count());

        var timeline = SlideTimeline.Compile(slide);
        using var start = new Barrier(Threads);
        var wrong = new List<string>[Threads];
        Thread[] threads =
        [
            .. Enumerable.Range(0, Threads).Select(number => new Thread(() =>
            {
                List<string> found = wrong[number] = [];
                int[] order = [.. Enumerable.Range(0, positions.Length)];
                new Random(number).Shuffle(order);
                start.SignalAndWait();
                foreach (int index in order)
                {
                    if (StateSnapshotWriter.Write(timeline.Evaluate(positions[index])) != expected[index])
                    {
                        found.Add(positions[index].ToString());
                    }
                }
            })),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.IsEmpty(wrong.SelectMany(static found => found));
    }
}
