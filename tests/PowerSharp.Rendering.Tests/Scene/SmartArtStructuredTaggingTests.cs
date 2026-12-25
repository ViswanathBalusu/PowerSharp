// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>A diagram tagged as nested lists (T18.32.03, FR-SMA-272).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-272")]
public sealed class SmartArtStructuredTaggingTests
{
    private static readonly RenderOptions s_lists = new() { Structure = StructureMode.Tagged, SmartArtTagging = SmartArtTagging.StructuredList };

    [TestMethod]
    public void Nodes_AreNestedListsWithTheDescriptionAsCaption()
    {
        using var deck = new SmartArtTestDeck(SmartArtLayout.OrganizationChart, new SmartArtCreateOptions { Nodes = [new("A", [new("B")]), new("C")] });
        deck.Frame.AltText = "Who is who";

        DisplayList list = deck.Build(s_lists).DisplayList;
        string tags = StructureDump.Of(list, text: true);

        Assert.DoesNotContain("Figure", tags);
        StructureTag caption = list.Resources.Tags.AsSpan().ToArray().OfType<StructureTag>().Single(static tag => tag.Role == StructureRole.Caption);
        Assert.AreEqual("Who is who", caption.ActualText);
        string structure = string.Join('\n', tags.Split('\n').Where(static line => !line.TrimStart().StartsWith("Artifact", StringComparison.Ordinal)));
        Assert.MatchesRegex(@"(?s)^Sect[^\n]*\n  L\n    Caption[^\n]*\n    LI\n      LBody[^\n]*A[^\n]*\n(?:        P[^\n]*\n)?        L\n          LI\n            LBody[^\n]*B[^\n]*\n    LI\n      LBody[^\n]*C", structure);
    }

    [TestMethod]
    public void DefaultStaysAFigure_WithTheCandidateWhenThereIsNoAltText()
    {
        using var deck = new SmartArtTestDeck();

        DisplayList list = deck.Build(new RenderOptions { Structure = StructureMode.Tagged }).DisplayList;

        StructureTag figure = list.Resources.Tags.AsSpan().ToArray().OfType<StructureTag>().Single(static tag => tag.Role == StructureRole.Figure);
        Assert.AreEqual("Basic Process diagram with 3 steps: Alpha, Beta, Gamma.", figure.AlternateText);
    }
}
