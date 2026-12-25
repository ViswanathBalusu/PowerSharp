// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt.Definitions;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>Libraries that a caller extends (T18.15.08): the definition is offered to <c>AddSmartArt</c> and <c>SetLayout</c>, and the built-in library stays as it is.</summary>
[TestClass]
[Requirement("FR-SMA-102")]
public sealed class LibraryExtensionTests
{
    private const string Custom = "urn:example:layout/blocks";

    private static readonly Rect2D s_bounds = new(Length.FromPoints(100), Length.FromPoints(80), Length.FromPoints(480), Length.FromPoints(320));

    [TestMethod]
    public void AddSmartArt_UsesTheDefinitionByItsIdentifier()
    {
        SmartArtLibrary library = SmartArtLibrary.BuiltIn.With(LayoutDefinitionBuilderTests.BasicBlockList(Custom, "Blocks").Build());
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);

        Assert.IsTrue(library.TryGetLayout(Custom, out LayoutDefinition? definition));
        SmartArtDiagram diagram = slide.Shapes.Shapes.AddSmartArt(s_bounds, definition, new SmartArtCreateOptions { Library = library, Nodes = [new("One"), new("Two")] }).Diagram;

        AssertCustom(diagram);
        Assert.HasCount(2, diagram.Nodes);
        Assert.AreEqual(3, diagram.Data.Points.Count(static point => point.PropertySet?.PresentationName is "block" or "blockGap"));

        using Presentation again = Formats.Pptx.SmartArt.SmartArtDeck.Reload(presentation);
        SmartArtDiagram read = again.Slides[0].Shapes.Shapes.OfType<SmartArtFrame>().Single().Diagram;
        AssertCustom(read);
        Assert.IsTrue(read.Definitions!.Layout!.Validate().IsValid);
        Assert.AreEqual("Blocks", read.Definitions.Layout.Titles[0].Value);
    }

    [TestMethod]
    public void SetLayout_UsesTheDefinitionOfTheLibrary()
    {
        // The identifier of a built-in layout gives the definition of the caller under the member of the enumeration.
        SmartArtLayoutInfo missing = SmartArtLibrary.BuiltIn.Layouts.First(static info => !info.IsAvailable);
        LayoutDefinition mine = LayoutDefinitionBuilderTests.BasicBlockList(missing.UniqueId, "Mine").Build();
        SmartArtLibrary library = SmartArtLibrary.BuiltIn.With(mine).With(LayoutDefinitionBuilderTests.BasicBlockList(Custom).Build());
        using var presentation = Presentation.Create();
        SmartArtDiagram diagram = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddSmartArt(s_bounds, SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new("One")] }).Diagram;

        diagram.SetLayout(missing.Layout, new LayoutChangeOptions(Library: library));
        Assert.AreEqual(missing.Layout, diagram.Layout);
        Assert.AreSame(mine, diagram.Definitions!.Layout);

        Assert.IsTrue(library.TryGetLayout(Custom, out LayoutDefinition? definition));
        diagram.SetLayout(definition, new LayoutChangeOptions(Library: library));
        AssertCustom(diagram);
        Assert.AreEqual("One", AgentText.GetText(diagram.Nodes.Single().Text));

        Assert.ThrowsExactly<FeatureNotSupportedException>(() => diagram.SetLayout(missing.Layout), "the built-in library has no definition still");
        AssertCustom(diagram);
    }

    [TestMethod]
    public void AddSmartArt_WithTheMemberOfAReplacedLayout_UsesTheDefinitionOfTheCaller()
    {
        SmartArtLayoutInfo missing = SmartArtLibrary.BuiltIn.Layouts.First(static info => !info.IsAvailable);
        LayoutDefinition mine = LayoutDefinitionBuilderTests.BasicBlockList(missing.UniqueId, "Mine").Build();
        using var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes;

        SmartArtDiagram diagram = shapes.AddSmartArt(s_bounds, missing.Layout, new SmartArtCreateOptions { Library = SmartArtLibrary.BuiltIn.With(mine) }).Diagram;

        Assert.AreSame(mine, diagram.Definitions!.Layout);
        Assert.HasCount(missing.DefaultNodeCount, diagram.Nodes);
        Assert.ThrowsExactly<FeatureNotSupportedException>(() => shapes.AddSmartArt(s_bounds, missing.Layout));
    }

    [TestMethod]
    public void BuiltIn_DoesNotChange()
    {
        SmartArtLibrary builtIn = SmartArtLibrary.BuiltIn;
        SmartArtLayoutInfo[] before = [.. builtIn.Layouts];
        Assert.IsTrue(builtIn.TryGetLayout(SmartArtLayout.BasicBlockList, out LayoutDefinition? original));

        SmartArtLibrary library = builtIn.With(LayoutDefinitionBuilderTests.BasicBlockList(Custom).Build()).With(LayoutDefinitionBuilderTests.BasicBlockList(original.UniqueId, "Other").Build());

        Assert.AreSame(builtIn, SmartArtLibrary.BuiltIn);
        Assert.AreSequenceEqual(before, builtIn.Layouts.ToArray());
        Assert.IsFalse(builtIn.TryGetLayout(Custom, out _));
        Assert.IsTrue(builtIn.TryGetLayout(SmartArtLayout.BasicBlockList, out LayoutDefinition? still));
        Assert.AreSame(original, still);
        Assert.IsTrue(library.TryGetLayout(SmartArtLayout.BasicBlockList, out LayoutDefinition? replaced));
        Assert.AreEqual("Other", replaced.Titles[0].Value);
    }

    private static void AssertCustom(SmartArtDiagram diagram)
    {
        Assert.AreEqual(SmartArtLayout.Custom, diagram.Layout);
        Assert.AreEqual(Custom, diagram.Definitions!.Layout!.UniqueId);
        Assert.AreEqual(Custom, diagram.Document.Point.PropertySet!.LayoutTypeId);
    }
}
