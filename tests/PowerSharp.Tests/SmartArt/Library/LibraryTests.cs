// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The loader of the library and the identities of diagrams (T18.11.03, spec 18 section 3.10).</summary>
[TestClass]
[Requirement("FR-SMA-093")]
[Requirement("FR-SMA-100")]
[Requirement("FR-SMA-101")]
public sealed class LibraryTests
{
    private const string Root = "urn:microsoft.com/office/officeart/2005/8/";

    [TestMethod]
    public void Identifiers_MapToMembersAndBack()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;

        Assert.HasCount(136, Enum.GetValues<SmartArtLayout>());
        Assert.HasCount(135, library.Layouts);
        foreach (SmartArtLayout layout in Enum.GetValues<SmartArtLayout>().Where(static layout => layout != SmartArtLayout.Custom))
        {
            Assert.AreEqual(layout, library.IdentifyLayout(library.Layouts.Single(info => info.Layout == layout).UniqueId));
        }

        Assert.AreSequenceEqual(Enum.GetNames<SmartArtColorStyle>(), library.ColorStyles.Select(static info => info.Name).ToArray());
        Assert.HasCount(38, library.ColorStyles);
        foreach (SmartArtStyleInfo info in library.ColorStyles)
        {
            Assert.AreEqual(info.Name, library.IdentifyColors(info.UniqueId).ToString());
        }

        Assert.AreSequenceEqual(Enum.GetNames<SmartArtQuickStyle>(), library.QuickStyles.Select(static info => info.Name).ToArray());
        Assert.HasCount(14, library.QuickStyles);
        foreach (SmartArtStyleInfo info in library.QuickStyles)
        {
            Assert.AreEqual(info.Name, library.IdentifyQuickStyle(info.UniqueId).ToString());
        }
    }

    [TestMethod]
    public void Identifiers_AreThoseOfTheSpec()
    {
        // The tables of spec 18 section 3.8, written out.
        string[] colors =
        [
            "accent0_1", "accent0_2", "accent0_3", "colorful1", "colorful2", "colorful3", "colorful4", "colorful5",
            .. Enumerable.Range(1, 6).SelectMany(static accent => Enumerable.Range(1, 5).Select(variant => FormattableString.Invariant($"accent{accent}_{variant}"))),
        ];
        Assert.AreSequenceEqual(colors.Select(static name => Root + "colors/" + name).ToArray(), SmartArtLibrary.BuiltIn.ColorStyles.Select(static info => info.UniqueId).ToArray());
        Assert.AreEqual(SmartArtColorStyle.ColoredOutlineAccent1, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/accent1_1"));
        Assert.AreEqual(SmartArtColorStyle.ColoredFillAccent2, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/accent2_2"));
        Assert.AreEqual(SmartArtColorStyle.GradientRangeAccent3, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/accent3_3"));
        Assert.AreEqual(SmartArtColorStyle.GradientLoopAccent4, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/accent4_4"));
        Assert.AreEqual(SmartArtColorStyle.TransparentGradientRangeAccent6, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/accent6_5"));
        Assert.AreEqual(SmartArtColorStyle.ColorfulAccentColors2To3, SmartArtLibrary.BuiltIn.IdentifyColors(Root + "colors/colorful2"));

        string[] styles = ["simple1", "simple2", "simple3", "simple4", "simple5", "3d1", "3d2", "3d3", "3d4", "3d5", "3d6", "3d7", "3d8", "3d9"];
        Assert.AreSequenceEqual(styles.Select(static name => Root + "quickstyle/" + name).ToArray(), SmartArtLibrary.BuiltIn.QuickStyles.Select(static info => info.UniqueId).ToArray());
        Assert.AreEqual(SmartArtQuickStyle.IntenseEffect, SmartArtLibrary.BuiltIn.IdentifyQuickStyle(Root + "quickstyle/simple5"));
        Assert.AreEqual(SmartArtQuickStyle.BirdsEyeScene, SmartArtLibrary.BuiltIn.IdentifyQuickStyle(Root + "quickstyle/3d9"));
    }

    [TestMethod]
    [DataRow("layout/process1", SmartArtLayout.BasicProcess)]
    [DataRow("layout/process1#1", SmartArtLayout.BasicProcess)]
    [DataRow("layout/process1#12", SmartArtLayout.BasicProcess)]
    [DataRow("layout/Process1", SmartArtLayout.Custom)]
    [DataRow("layout/process1#", SmartArtLayout.Custom)]
    [DataRow("layout/process1#a", SmartArtLayout.Custom)]
    [DataRow("layout/process1 ", SmartArtLayout.Custom)]
    [DataRow("colors/accent1_2", SmartArtLayout.Custom)]
    public void Identify_ComparesExactly_ButForTheSuffixOfPowerPoint(string name, SmartArtLayout expected)
    {
        Assert.AreEqual(expected, SmartArtLibrary.BuiltIn.IdentifyLayout(Root + name));
    }

    [TestMethod]
    public void UnknownIdentifiers_HaveNoIdentity()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;

        Assert.AreEqual(SmartArtLayout.Custom, library.IdentifyLayout(string.Empty));
        Assert.IsNull(library.IdentifyColors(Root + "colors/accent7_1"));
        Assert.IsNull(library.IdentifyQuickStyle("#1"));
        Assert.ThrowsExactly<ArgumentNullException>(() => library.IdentifyLayout(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => library.IdentifyColors(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => library.IdentifyQuickStyle(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => library.TryGetLayout(null!, out _));
    }

    [TestMethod]
    public void Definitions_AreReadOnFirstUse_AndOnce()
    {
        var library = new SmartArtLibrary();
        _ = library.Layouts.Count + library.ColorStyles.Count + library.QuickStyles.Count;
        _ = library.IdentifyLayout(Root + "layout/default");
        Assert.AreEqual(0, library.ReadCount);

        Assert.IsTrue(library.TryGetLayout(SmartArtLayout.BasicBlockList, out LayoutDefinition? layout));
        Assert.AreEqual(1, library.ReadCount);
        Assert.IsTrue(library.TryGetLayout(Root + "layout/default", out LayoutDefinition? again));
        Assert.AreSame(layout, again);
        Assert.AreEqual(1, library.ReadCount);

        Assert.IsTrue(library.TryGetColors(SmartArtColorStyle.ColoredFillAccent1, out ColorsDefinition? colors));
        Assert.IsTrue(library.TryGetQuickStyle(SmartArtQuickStyle.SimpleFill, out QuickStyleDefinition? style));
        Assert.AreEqual(3, library.ReadCount);
        Assert.AreEqual((Root + "layout/default", Root + "colors/accent1_2", Root + "quickstyle/simple1"), (layout.UniqueId, colors.UniqueId, style.UniqueId));
    }

    [TestMethod]
    [Requirement("NFR-SMA-006")]
    public void FirstAccessFromManyThreads_GivesOneObject()
    {
        var library = new SmartArtLibrary();
        var layouts = new LayoutDefinition?[64];
        var colors = new ColorsDefinition?[64];

        _ = Parallel.For(0, 64, i =>
        {
            _ = library.TryGetLayout(SmartArtLayout.OrganizationChart, out layouts[i]);
            _ = library.TryGetColors(SmartArtColorStyle.GradientLoopAccent6, out colors[i]);
        });

        Assert.IsNotNull(layouts[0]);
        Assert.IsNotNull(colors[0]);
        Assert.IsTrue(layouts.All(layout => ReferenceEquals(layout, layouts[0])) && colors.All(item => ReferenceEquals(item, colors[0])));
        Assert.AreEqual(2, library.ReadCount);
    }

    [TestMethod]
    public void IsAvailable_TellsWhatCanBeCreated()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn;

        foreach (SmartArtLayoutInfo info in library.Layouts)
        {
            Assert.AreEqual(info.IsAvailable, library.TryGetLayout(info.Layout, out LayoutDefinition? layout), info.Title);
            Assert.IsTrue(layout is null || (layout.UniqueId == info.UniqueId && layout.Titles.Single().Value == info.Title), info.Title);
        }

        foreach (SmartArtLayout layout in (SmartArtLayout[])[SmartArtLayout.BasicBlockList, SmartArtLayout.VerticalBulletList, SmartArtLayout.BasicProcess, SmartArtLayout.BasicChevronProcess, SmartArtLayout.OrganizationChart])
        {
            Assert.IsTrue(library.Layouts.Single(info => info.Layout == layout).IsAvailable, layout.ToString());
        }

        Assert.IsFalse(library.TryGetLayout(SmartArtLayout.Custom, out _));
        Assert.IsFalse(library.TryGetLayout((SmartArtLayout)999, out _));

        // PowerPoint 16.0 build 20625 has no Sunset Scene to observe.
        Assert.IsTrue(library.ColorStyles.All(static info => info.IsAvailable));
        Assert.AreEqual(nameof(SmartArtQuickStyle.SunsetScene), library.QuickStyles.Single(static info => !info.IsAvailable).Name);
        Assert.IsFalse(library.TryGetQuickStyle(SmartArtQuickStyle.SunsetScene, out _));
    }

    [TestMethod]
    public void LayoutInfo_HasTheMetadataOfTheTable()
    {
        SmartArtLayoutInfo chart = SmartArtLibrary.BuiltIn.Layouts.Single(static info => info.Layout == SmartArtLayout.OrganizationChart);

        Assert.AreEqual(new SmartArtLayoutInfo(SmartArtLayout.OrganizationChart, Root + "layout/orgChart1", "Organization Chart", SmartArtCategory.Hierarchy, "P0", 1, 12, 0, true, 0, true), chart);
    }

    [TestMethod]
    [Requirement("FR-SMA-102")]
    public void With_AddsADefinitionToANewLibrary()
    {
        SmartArtLibrary builtIn = SmartArtLibrary.BuiltIn;
        LayoutDefinition first = Definition("urn:example:row", "Row", "process");
        LayoutDefinition second = Definition("urn:example:row", "Row 2", "custom");

        SmartArtLibrary library = builtIn.With(first);

        Assert.HasCount(136, library.Layouts);
        Assert.HasCount(135, builtIn.Layouts);
        Assert.IsTrue(library.TryGetLayout("urn:example:row", out LayoutDefinition? found));
        Assert.AreSame(first, found);
        Assert.IsFalse(builtIn.TryGetLayout("urn:example:row", out _));
        SmartArtLayoutInfo info = library.Layouts[^1];
        Assert.AreEqual((SmartArtLayout.Custom, "urn:example:row", "Row", SmartArtCategory.Process, true), (info.Layout, info.UniqueId, info.Title, info.Category, info.IsAvailable));
        Assert.AreEqual(SmartArtLayout.Custom, library.IdentifyLayout("urn:example:row"));

        SmartArtLibrary replaced = library.With(second);
        Assert.HasCount(136, replaced.Layouts);
        Assert.AreEqual(("Row 2", SmartArtCategory.Other), (replaced.Layouts[^1].Title, replaced.Layouts[^1].Category));
        Assert.IsTrue(library.TryGetLayout("urn:example:row", out found));
        Assert.AreSame(first, found);
        Assert.ThrowsExactly<ArgumentNullException>(() => builtIn.With(null!));
        Assert.ThrowsExactly<ArgumentException>(() => builtIn.With(Definition(string.Empty, "None", "list")));
    }

    [TestMethod]
    [Requirement("FR-SMA-102")]
    public void With_TakesThePlaceOfABuiltInLayout()
    {
        SmartArtLayoutInfo missing = SmartArtLibrary.BuiltIn.Layouts.First(static info => !info.IsAvailable);
        LayoutDefinition definition = Definition(missing.UniqueId, "Mine", "list");

        SmartArtLibrary library = SmartArtLibrary.BuiltIn.With(definition);

        Assert.HasCount(135, library.Layouts);
        Assert.IsTrue(library.TryGetLayout(missing.Layout, out LayoutDefinition? found));
        Assert.AreSame(definition, found);
        Assert.AreEqual(missing with { IsAvailable = true }, library.Layouts.Single(info => info.Layout == missing.Layout));
        Assert.IsFalse(SmartArtLibrary.BuiltIn.TryGetLayout(missing.Layout, out _));
    }

    [TestMethod]
    [Requirement("FR-SMA-002")]
    [DataRow("layout/vList2", "colors/colorful1", "quickstyle/3d2", SmartArtLayout.VerticalBulletList, SmartArtColorStyle.ColorfulAccentColors, SmartArtQuickStyle.Inset)]
    [DataRow("layout/vList2#1", "colors/colorful1#1", "quickstyle/3d2#3", SmartArtLayout.VerticalBulletList, SmartArtColorStyle.ColorfulAccentColors, SmartArtQuickStyle.Inset)]
    [DataRow("layout/mine", "colors/mine", "quickstyle/mine", SmartArtLayout.Custom, null, null)]
    public void Diagram_ReportsTheIdentityOfItsDefinitions(string layout, string colors, string style, SmartArtLayout expectedLayout, SmartArtColorStyle? expectedColors, SmartArtQuickStyle? expectedStyle)
    {
        // The definitions say one thing and the document point another: the definitions count.
        var deck = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"><dgm:prSet loTypeId=\"" + Root + "layout/default\" csTypeId=\"" + Root + "colors/accent1_2\" qsTypeId=\"" + Root + "quickstyle/simple1\"/></dgm:pt></dgm:ptLst><dgm:cxnLst/>",
        };
        SmartArtDiagram diagram = deck.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            diagram.Definitions = new SmartArtDefinitions(
                () => new LayoutDefinition(new LayoutNode()) { UniqueId = Root + layout }, () => new QuickStyleDefinition { UniqueId = Root + style }, () => new ColorsDefinition { UniqueId = Root + colors });
            Assert.AreEqual((expectedLayout, expectedColors, expectedStyle), (diagram.Layout, diagram.ColorStyle, diagram.QuickStyle));

            // Without readable definitions the document point tells it.
            diagram.Definitions = new SmartArtDefinitions(static () => null, static () => null, static () => null);
            Assert.AreEqual((SmartArtLayout.BasicBlockList, SmartArtColorStyle.ColoredFillAccent1, SmartArtQuickStyle.SimpleFill), (diagram.Layout, diagram.ColorStyle, diagram.QuickStyle));
        }
    }

    [TestMethod]
    [Requirement("FR-SMA-002")]
    public void NewFrame_HasNoIdentity()
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;

        Assert.AreEqual((SmartArtLayout.Custom, null, null), (diagram.Layout, diagram.ColorStyle, diagram.QuickStyle));
    }

    private static LayoutDefinition Definition(string uniqueId, string title, string category)
    {
        return new LayoutDefinition(new LayoutNode()) { UniqueId = uniqueId, Titles = [new LocalizedText(string.Empty, title)], Categories = [new DefinitionCategory(category, 1)] };
    }
}
