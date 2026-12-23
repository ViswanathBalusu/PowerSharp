// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>What a page is made of (T24.25.03, TR-SCN-003, spec 24 section 4.3): snapshots, and next to them what the specification says about each fixture.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-003")]
public sealed class CompositionSuite
{
    [TestMethod]
    [Requirement("TR-SCN-001")]
    [DataRow("layering")]
    [DataRow("placeholders")]
    [DataRow("visibility")]
    [DataRow("missing")]
    public void Group_MatchesItsSnapshots(string group)
    {
        SuiteRunner.Run(group);
    }

    /// <summary>The slide hides the shapes of the layout and the master, the layout only those of the master; placeholders of both are never drawn on a slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-040")]
    [Requirement("FR-SCN-041")]
    [Requirement("FR-SCN-042")]
    [Requirement("FR-SCN-045")]
    [DataRow("SlideShows_LayoutShows", "master layout slide")]
    [DataRow("SlideShows_LayoutHides", "layout slide")]
    [DataRow("SlideHides_LayoutShows", "slide")]
    [DataRow("SlideHides_LayoutHides", "slide")]
    [DataRow("LayoutPage_Shows", "master layout layoutTitle")]
    [DataRow("LayoutPage_Hides", "layout layoutTitle")]
    [DataRow("MasterPage", "master masterTitle")]
    public void Layers_AreDrawnFromTheBottomUp(string fixture, string shapes)
    {
        using SuitePage page = SuiteRunner.Open("layering", fixture);

        Assert.AreEqual(shapes, page.Names);
        foreach (DrawnCommand command in page.Of("master"))
        {
            Assert.AreEqual((Opcode.FillPath, "C00000", 1f), (command.Opcode, command.Color, command.Bounds.X));
        }
    }

    /// <summary>On their own pages the texts of placeholders are prompts, which are drawn only on request (RR-DOM-010).</summary>
    [TestMethod]
    [Requirement("FR-SCN-045")]
    [Requirement("RR-DOM-010")]
    [DataRow("LayoutPage_Shows", "master: FillPath|layout: FillPath|layoutTitle: FillPath")]
    [DataRow("LayoutPage_Prompts", "master: FillPath|layout: FillPath|layoutTitle: FillPath Layout")]
    [DataRow("MasterPage", "master: FillPath|masterTitle: FillPath")]
    [DataRow("MasterPage_Prompts", "master: FillPath|masterTitle: FillPath Master")]
    public void LayoutAndMasterPages_DrawTheirOwnPlaceholders(string fixture, string expected)
    {
        using SuitePage page = SuiteRunner.Open("layering", fixture);

        Assert.AreEqual(expected, Describe(page));
    }

    [TestMethod]
    [Requirement("FR-SCN-043")]
    [Requirement("FR-SCN-044")]
    [DataRow("Title_Empty", "")]
    [DataRow("Title_Empty_Rendered", "title: FillPath StrokePath Name the quarter")]
    [DataRow("Title_Filled", "title: FillPath StrokePath Results")]
    [DataRow("FooterOfTheLayout", "own: FillPath")]
    [DataRow("FooterOfTheSlide", "own: FillPath|slideFooter: FillPath Slide")]
    public void Placeholders_AreDrawnWithTheirTextOrNotAtAll(string fixture, string expected)
    {
        using SuitePage page = SuiteRunner.Open("placeholders", fixture);

        Assert.AreEqual(expected, Describe(page));
    }

    [TestMethod]
    [Requirement("FR-SCN-046")]
    [DataRow("Hidden", "shown")]
    [DataRow("Hidden_Rendered", "hidden inTheHiddenGroup shown")]
    public void HiddenShapesAndGroups_AreDrawnOnlyOnRequest(string fixture, string shapes)
    {
        using SuitePage page = SuiteRunner.Open("visibility", fixture);

        Assert.AreEqual(shapes, page.Names);
    }

    /// <summary>A layout that belongs to no master has no ref, so its shape is found by the ref of the slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-049")]
    [DataRow("NoLayout", "alone")]
    [DataRow("NoMaster", "slide:256 alone")]
    public void AMissingLayoutOrMaster_LeavesTheRest(string fixture, string shapes)
    {
        using SuitePage page = SuiteRunner.Open("missing", fixture);

        Assert.AreEqual(shapes, page.Names);
        Assert.AreEqual("PS2401", page.Codes);
    }

    private static string Describe(SuitePage page)
    {
        return string.Join('|', page.Names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name =>
            name + ": " + string.Join(' ', page.Of(name).Select(static command => command.Run?.SourceText ?? command.Opcode.ToString()))));
    }
}
