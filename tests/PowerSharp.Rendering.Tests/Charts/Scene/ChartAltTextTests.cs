// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>The figure of a chart has a description (T17.31.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-195")]
public sealed class ChartAltTextTests
{
    private static readonly RenderOptions s_tagged = new()
    {
        Structure = StructureMode.Tagged,
        Charts = new ChartRenderOptions { Accessibility = new ChartAccessibilityOptions { DataTable = HiddenDataTableMode.Off } },
    };

    [TestMethod]
    public void WithoutAltText_HasTheSummaryAndTheTitle()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.SetTitle("Sales");

        string tree = StructureDump.Of(deck.Build(s_tagged).DisplayList);

        string expected = chart.CreateSummary().AltText;
        Assert.Contains("lustered column chart", expected);
        Assert.Contains($"Figure title=\"Sales\" alt=\"{expected}\"", tree);
        Assert.IsTrue(HasNote(deck, chart));
    }

    [TestMethod]
    public void WithAltText_IsUnchanged()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = chart.SetTitle("Sales");
        chart.Frame.AltText = "Written by a person";

        string tree = StructureDump.Of(deck.Build(s_tagged).DisplayList);

        Assert.Contains("Figure alt=\"Written by a person\"", tree);
        Assert.IsFalse(HasNote(deck, chart));
    }

    [TestMethod]
    public void Decorative_IsAnArtifact()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.Frame.IsDecorative = true;

        Assert.DoesNotContain("Figure", StructureDump.Of(deck.Build(s_tagged).DisplayList));
        Assert.IsFalse(HasNote(deck, chart));
    }

    [TestMethod]
    public void TurnedOff_HasNoDescription()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        var off = new ChartRenderOptions { Accessibility = new ChartAccessibilityOptions { UseSummaryAltText = false, DataTable = HiddenDataTableMode.Off } };

        Assert.DoesNotContain("alt=", StructureDump.Of(deck.Build(s_tagged with { Charts = off }).DisplayList));
        Assert.IsFalse(HasNote(deck, chart, new ChartLayoutOptions { Charts = off }));
    }

    private static bool HasNote(ChartTestDeck deck, Chart chart, ChartLayoutOptions? options = null)
    {
        return deck.GetLayout(chart, options).Notes.Any(static note => note.Kind == ChartLayoutNoteKind.AltTextGenerated);
    }
}
