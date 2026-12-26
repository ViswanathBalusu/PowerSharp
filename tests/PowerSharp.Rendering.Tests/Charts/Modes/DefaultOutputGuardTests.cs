// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Modes;

/// <summary>T17.33.04, TR-CHR-042: nothing of the modes is seen until somebody asks for them. The committed lists have the hash of the drawing of a new chart of every type and of every chart of the corpus.</summary>
[TestClass]
[Requirement("TR-CHR-042")]
public sealed class DefaultOutputGuardTests
{
    private static readonly RenderOptions s_modes = new() { Charts = new ChartRenderOptions { ColorVisionSafe = true, ResolveLabelCollisions = true } };

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void EveryType_LooksAsBefore()
    {
        var list = new StringBuilder();
        int changed = 0;
        foreach (ChartType type in ChartTypes.All.Where(static type => type is not (ChartType.Combination or ChartType.Unknown)))
        {
            using var deck = new ChartTestDeck();
            _ = deck.Slide.Shapes.Shapes.AddChart(type, new Rect2D(Length.FromPoints(100), Length.FromPoints(50), Length.FromPoints(500), Length.FromPoints(300)));

            string usual = TestSceneEnvironment.Text(deck.Build());
            string modes = TestSceneEnvironment.Text(deck.Build(s_modes));

            Assert.AreEqual(usual, TestSceneEnvironment.Text(deck.Build()), type + " after a drawing with the modes");
            changed += usual == modes ? 0 : 1;
            _ = list.Append(type).Append(' ').AppendLine(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(usual))));
        }

        // The modes do something, or this test would guard nothing.
        Assert.IsGreaterThan(ChartTypes.All.Count / 2, changed);
        PowerSharp.Testing.Snapshots.Snapshot.Match(list.ToString().ReplaceLineEndings("\n"), "sha256");
    }

    /// <summary>The same for the charts of the corpus, which PowerPoint wrote: with labels, axes, titles and views that new charts do not have.</summary>
    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    [DataRow("charts-default")]
    [DataRow("charts-labels")]
    [DataRow("charts-axes")]
    [DataRow("charts-view3d")]
    [DataRow("charts-title-legend")]
    public void EveryChartOfTheCorpus_LooksAsBefore(string feature)
    {
        using Presentation deck = PowerPointRenders.Deck(feature);
        using var fonts = new ChartTestDeck();
        var disabled = new RenderOptions { Charts = new ChartRenderOptions { ColorVisionSafe = false, ResolveLabelCollisions = false } };
        var list = new StringBuilder();
        int changed = 0;
        for (int i = 0; i < deck.Slides.Count; i++)
        {
            string usual = Draw(i, new RenderOptions());
            changed += usual == Draw(i, s_modes) ? 0 : 1;

            Assert.AreEqual(usual, Draw(i, disabled), $"slide {i + 1} with the modes switched off");
            _ = list.Append(i + 1).Append(' ').AppendLine(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(usual))));
        }

        Assert.IsGreaterThan(deck.Slides.Count / 2, changed);
        PowerSharp.Testing.Snapshots.Snapshot.Match(list.ToString().ReplaceLineEndings("\n"), feature);

        string Draw(int slide, RenderOptions options)
        {
            using var session = RenderSession.Create(deck, options, fonts.Fonts);
            return TestSceneEnvironment.Text(session.BuildPage(session.GetPages(PageSelection.AllSlides with { IncludeHidden = true })[slide]));
        }
    }
}
