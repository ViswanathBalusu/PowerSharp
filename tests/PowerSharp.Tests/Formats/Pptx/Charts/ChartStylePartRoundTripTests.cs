// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

[TestClass]
public sealed class ChartStylePartRoundTripTests
{
    [TestMethod]
    public void TheEntriesAreReadWithTheirContent()
    {
        ChartStylePart part = StyleDecks.With(StyleDecks.Style, null).LoadChart().StylePart!;

        Assert.AreEqual(201, part.Id);
        Assert.AreEqual(4, part.Entries.Count);
        ChartStyleEntry title = part.Get(ChartStyleElement.AxisTitle)!;
        Assert.AreEqual(ThemeFontCollectionIndex.Minor, title.FontRef!.Value.Collection);
        Assert.IsNotNull(title.FontRef.Value.Color);
        Assert.IsNotNull(title.DefaultRun);
        Assert.IsNotNull(title.Body);
        ChartStyleEntry point = part.Get(ChartStyleElement.DataPoint)!;
        Assert.AreEqual(ChartStyleEntryModifiers.AllowNoFillOverride | ChartStyleEntryModifiers.AllowNoLineOverride, point.Modifiers);
        Assert.AreEqual(1.5, point.LineWidthScale);
        Assert.AreEqual(1, point.FillRef!.Value.Index);
        Assert.IsNull(point.FillStyleColor!.Index);
        Assert.IsTrue(point.FillStyleColor.IgnoreColorStyleTransforms);
        Assert.AreEqual(ColorTransformKind.Shade, point.FillStyleColor.Transforms.Single().Kind);
        Assert.IsNotNull(point.ShapeProperties!.Fill);
        Assert.AreEqual(new MarkerLayout(MarkerSymbol.Diamond, 7), part.Get(ChartStyleElement.DataPointMarkerLayout)!.MarkerLayout);
        Assert.AreEqual(3, part.Get(ChartStyleElement.Wall)!.FontStyleColor!.Index);
        Assert.IsNull(part.Get(ChartStyleElement.Title));
    }

    // The part of a Strict package has the DrawingML namespace of that class and percentages with a sign.
    [TestMethod]
    public void AStrictPart_IsReadLikeATransitionalOne()
    {
        string strict = StyleDecks.Style.Replace(OoxmlNamespaces.DrawingMlTransitional, OoxmlNamespaces.DrawingMlStrict, StringComparison.Ordinal);
        Assert.AreNotEqual(StyleDecks.Style, strict);
        ChartStylePart expected = StyleDecks.With(StyleDecks.Style, null).LoadChart().StylePart!;
        ChartStylePart part = StyleDecks.With(strict, null).LoadChart().StylePart!;

        ChartStyleEntry title = part.Get(ChartStyleElement.AxisTitle)!;
        Assert.AreEqual(expected.Get(ChartStyleElement.AxisTitle)!.FontRef, title.FontRef);
        Assert.IsNotNull(title.FontRef!.Value.Color);
        Assert.IsNotNull(title.DefaultRun);
        ChartStyleEntry point = part.Get(ChartStyleElement.DataPoint)!;
        Assert.AreEqual(ColorTransformKind.Shade, point.FillStyleColor!.Transforms.Single().Kind);
        Assert.IsNotNull(point.ShapeProperties!.Fill);
    }

    [TestMethod]
    public void AChangedNumberIsWrittenAndTheRestStays()
    {
        Presentation presentation = StyleDecks.With(StyleDecks.Style, null).Load();
        ChartDeck.FrameOf(presentation).Chart.StylePart!.Id = 202;

        byte[] saved = ChartDeck.Save(presentation);

        var written = XElement.Parse(ChartDeck.Text(saved, "ppt/charts/style1.xml"));
        var read = XElement.Parse(StyleDecks.Style);
        Assert.AreEqual("202", (string?)written.Attribute("id"));
        Assert.IsTrue(read.Elements().Zip(written.Elements()).All(static pair => XNode.DeepEquals(pair.First, pair.Second)));
        Assert.AreEqual(read.Elements().Count(), written.Elements().Count());
    }
}
