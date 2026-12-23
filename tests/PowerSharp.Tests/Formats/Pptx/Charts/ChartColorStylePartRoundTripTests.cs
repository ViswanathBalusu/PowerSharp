// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

[TestClass]
public sealed class ChartColorStylePartRoundTripTests
{
    [TestMethod]
    public void TheColorsAndVariationsAreRead()
    {
        ChartColorStylePart part = StyleDecks.With(null, StyleDecks.Colors).LoadChart().ColorStylePart!;

        Assert.AreEqual((16, ColorStyleMethod.WithinLinear), (part.Id, part.Method));
        Assert.AreEqual(2, part.Colors.Count);
        Assert.AreEqual("0,2", string.Join(',', part.Variations.Select(static variation => variation.Transforms.Count)));
    }

    [TestMethod]
    public void AStrictPart_IsReadLikeATransitionalOne()
    {
        string strict = StyleDecks.Colors.Replace(OoxmlNamespaces.DrawingMlTransitional, OoxmlNamespaces.DrawingMlStrict, StringComparison.Ordinal);
        Assert.AreNotEqual(StyleDecks.Colors, strict);
        ChartColorStylePart part = StyleDecks.With(null, strict).LoadChart().ColorStylePart!;

        Assert.AreEqual(2, part.Colors.Count);
        Assert.AreEqual("0,2", string.Join(',', part.Variations.Select(static variation => variation.Transforms.Count)));
    }

    [TestMethod]
    public void AnUnknownMethodIsKept()
    {
        Presentation presentation = StyleDecks.With(null, StyleDecks.Colors.Replace("withinLinear", "spiral", StringComparison.Ordinal)).Load();
        ChartColorStylePart part = ChartDeck.FrameOf(presentation).Chart.ColorStylePart!;
        ColorStyleMethod read = part.Method;
        part.Id = 17;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual(ColorStyleMethod.Unknown, read);
        var written = XElement.Parse(ChartDeck.Text(saved, "ppt/charts/colors1.xml"));
        Assert.AreEqual(("spiral", "17"), ((string?)written.Attribute("meth"), (string?)written.Attribute("id")));
    }

    [TestMethod]
    public void AChangedMethodIsWritten()
    {
        Presentation presentation = StyleDecks.With(null, StyleDecks.Colors).Load();
        ChartColorStylePart part = ChartDeck.FrameOf(presentation).Chart.ColorStylePart!;
        part.Method = ColorStyleMethod.AcrossLinear;

        byte[] saved = ChartDeck.Save(presentation);

        Assert.AreEqual("acrossLinear", (string?)XElement.Parse(ChartDeck.Text(saved, "ppt/charts/colors1.xml")).Attribute("meth"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => part.Method = ColorStyleMethod.Unknown);
    }
}
