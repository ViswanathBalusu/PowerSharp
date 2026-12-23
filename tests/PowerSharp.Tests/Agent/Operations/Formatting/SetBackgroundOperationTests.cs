// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>setBackground</c> (T10.17.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-414")]
[Requirement("TR-FMT-012")]
public sealed class SetBackgroundOperationTests
{
    [TestMethod]
    public void AFillAndAThemeStyle_AreSet_OnSlidesAndMasters()
    {
        Presentation slide = FormatOps.Run("""{ "op": "setBackground", "target": "@L", "fill": "accent5", "shadeToTitle": true }""");
        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent5)), slide.Slides[0].Background.Properties!.Fill);
        Assert.IsTrue(slide.Slides[0].Background.Properties!.ShadeToTitle);
        Assert.IsNull(slide.Slides[1].Background.Properties);

        Presentation master = FormatOps.Run("""{ "op": "setBackground", "target": "@M", "themeStyle": { "index": 2, "color": "accent1" } }""");
        Assert.AreEqual(1002, master.Masters[0].Background.StyleReference!.Index);
    }

    [TestMethod]
    public void Inherit_RemovesTheOwnBackground()
    {
        Presentation deck = FormatOps.Deck();
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setBackground", "target": "@L", "fill": "accent5" }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setBackground", "target": "@L", "fill": "inherit" }"""));

        Assert.IsNull(deck.Slides[0].Background.Properties);
    }

    [TestMethod]
    [DataRow("""{ "op": "setBackground", "target": "@S", "fill": "accent1" }""", "PSA1011", "/target")]
    [DataRow("""{ "op": "setBackground", "target": "@L", "themeStyle": { "index": 9 } }""", "PSA1012", "/themeStyle/index")]
    [DataRow("""{ "op": "setBackground", "target": "@L", "fill": "group" }""", "PSA3805", "/fill")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}
