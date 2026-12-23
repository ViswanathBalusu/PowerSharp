// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The progress of a build (FR-AIX-143, FR-DIA-210 to FR-DIA-214).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-143")]
[Requirement("FR-DIA-211")]
public sealed class BuildProgressTests
{
    private const string Outline = """
        {"title":"Plan","slides":[{"kind":"title","title":"Plan"},{"kind":"bullets","title":"Goals","bullets":[{"text":"Grow"}]}],
         "sections":[{"name":"More","slides":[{"kind":"bullets","title":"Risks","bullets":[{"text":"Costs"}]}]}]}
        """;

    [TestMethod]
    public void Build_ReportsEverySlideThenLintThenTheEnd()
    {
        var clock = new TestClock();
        var reports = new List<ProgressInfo>();
        var options = new BuildOptions
        {
            Progress = new Handler(info =>
            {
                reports.Add(info);

                // Every report is a step of its own, so that none is throttled away.
                clock.Advance(TimeSpan.FromSeconds(1));
            }),
            TimeProvider = clock,
        };

        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(Outline), options);

        using Presentation deck = result.Presentation!;

        // The start, three slides of 0.9 x 0.95 / 4 each, the finishing operation, the end of the batch, lint and the end.
        Assert.AreEqual(
            "0:Applying:0 0.214:Applying:1 0.428:Applying:2 0.641:Applying:3 0.855:Applying:3 0.9:Applying:3 0.9:Linting:3 1:Linting:3",
            string.Join(' ', reports.Select(static r => FormattableString.Invariant($"{Math.Round(r.Fraction, 3)}:{r.Phase}:{r.Completed}"))));
        Assert.IsTrue(reports.All(static r => r is { Total: 3, Unit: ProgressUnit.Slides }));
    }

    [TestMethod]
    [Requirement("FR-DIA-212")]
    public void Build_WithAClockThatStands_ReportsOnlyTheStartLintAndTheEnd()
    {
        var reports = new List<ProgressInfo>();

        DeckBuilder.Build(DeckOutline.FromJson(Outline), new BuildOptions { Progress = new Handler(reports.Add), TimeProvider = new TestClock() }).Presentation!.Dispose();

        Assert.AreEqual(
            "0:Applying 0.9:Applying 0.9:Linting 1:Linting",
            string.Join(' ', reports.Select(static r => FormattableString.Invariant($"{Math.Round(r.Fraction, 3)}:{r.Phase}"))));
    }

    [TestMethod]
    [Requirement("FR-DIA-214")]
    [DataRow(0.0)]
    [DataRow(0.5)]
    [DataRow(0.9)]
    [DataRow(1.0)]
    public void Build_HandlerThatThrows_ItsExceptionPropagates(double at)
    {
        var failure = new FormatException("handler");
        var clock = new TestClock();
        var options = new BuildOptions
        {
            Progress = new Handler(info =>
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                if (info.Fraction >= at)
                {
                    throw failure;
                }
            }),
            TimeProvider = clock,
        };

        Assert.AreSame(failure, Assert.ThrowsExactly<FormatException>(() => DeckBuilder.Build(DeckOutline.FromJson(Outline), options)));
    }

    private sealed class Handler(Action<ProgressInfo> report) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            report(value);
        }
    }
}
