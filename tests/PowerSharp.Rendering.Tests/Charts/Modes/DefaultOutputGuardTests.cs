// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Modes;

/// <summary>T17.33.04, TR-CHR-042: nothing of the modes is seen until somebody asks for them. The committed list has the hash of the drawing of a new chart of every type.</summary>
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
}
