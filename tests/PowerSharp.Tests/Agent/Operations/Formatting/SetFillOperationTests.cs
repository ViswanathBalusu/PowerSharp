// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>setFill</c> (T10.16.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-410")]
[Requirement("TR-FMT-012")]
public sealed class SetFillOperationTests
{
    [TestMethod]
    public void AColor_IsDeclaredOnEveryTarget()
    {
        Presentation deck = FormatOps.Run("""{ "op": "setFill", "targets": [ "@S", "@C", "@P", "@G" ], "fill": { "theme": "accent3", "lumMod": 0.75 } }""");

        var fill = (SolidFill)((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Fill!;
        Assert.AreEqual(SchemeColor.Accent3, fill.Color.Scheme);
        Assert.AreEqual(fill, ((Connector)FormatOps.ShapeOf(deck, "C")).Format.Fill);
        Assert.AreEqual(fill, ((PictureFrame)FormatOps.ShapeOf(deck, "P")).Format.Fill);
        Assert.AreEqual(fill, ((GroupShape)FormatOps.ShapeOf(deck, "G")).Format.Fill);
        Assert.IsNull(((AutoShape)FormatOps.ShapeOf(deck, "K")).Format.Fill);
    }

    [TestMethod]
    public void AGradientAndAPattern_AreWrittenAsGiven()
    {
        Presentation gradient = FormatOps.Run("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "gradient", "angle": 90, "stops": [ { "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" } ] } }""");
        var fill = (GradientFill)((AutoShape)FormatOps.ShapeOf(gradient, "S")).Format.Fill!;
        Assert.AreEqual(Angle.Quarter, ((LinearShading)fill.Shading!).Angle);
        Assert.AreEqual(100_000, fill.Stops[1].Position.Units);

        Presentation pattern = FormatOps.Run("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "pattern", "preset": "dkDnDiag", "foreground": "accent2" } }""");
        var hatch = (PatternFill)((AutoShape)FormatOps.ShapeOf(pattern, "S")).Format.Fill!;
        Assert.AreEqual(PresetPattern.DarkDownwardDiagonal, hatch.Pattern);
        Assert.AreEqual(SchemeColor.Background1, hatch.Background!.Scheme);
    }

    [TestMethod]
    public void APicture_IsAddedAndCovered()
    {
        string uri = "data:image/png;base64," + Convert.ToBase64String(Tests.Formatting.PictureFillFittingTests.Png(100, 100));
        Presentation deck = FormatOps.Run("{ \"op\": \"setFill\", \"targets\": [ \"@S\" ], \"fill\": { \"type\": \"picture\", \"mode\": \"cover\", \"transparency\": 0.25, \"image\": \"" + uri + "\" } }");

        var fill = (PictureFill)((AutoShape)FormatOps.ShapeOf(deck, "S")).Format.Fill!;

        // A square picture in a 2:1 box loses a quarter at the top and at the bottom.
        Assert.AreEqual(25_000, fill.SourceRect!.Value.Top.Units);
        Assert.AreEqual(25_000, fill.SourceRect.Value.Bottom.Units);
        Assert.AreEqual(75_000, ((AlphaModulateFixedEffect)fill.Blip.Effects.Single()).Amount.Units);
    }

    [TestMethod]
    public void NoneInheritGroupAndBackground_SayWhereTheFillComesFrom()
    {
        Assert.AreEqual(Fill.None, ((AutoShape)FormatOps.ShapeOf(FormatOps.Run("""{ "op": "setFill", "targets": [ "@S" ], "fill": "none" }"""), "S")).Format.Fill);
        Assert.AreEqual(Fill.Group, ((AutoShape)FormatOps.ShapeOf(FormatOps.Run("""{ "op": "setFill", "targets": [ "@K" ], "fill": "group" }"""), "K")).Format.Fill);
        Assert.IsTrue(((AutoShape)FormatOps.ShapeOf(FormatOps.Run("""{ "op": "setFill", "targets": [ "@S" ], "fill": "background" }"""), "S")).UseBackgroundFill);
    }

    [TestMethod]
    [DataRow("""{ "op": "setFill", "targets": [ "@T" ], "fill": "accent1" }""", "PSA1008", "/targets/0")]
    [DataRow("""{ "op": "setFill", "targets": [ "@C" ], "fill": "background" }""", "PSA1008", "/targets/0")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": "group" }""", "PSA1013", "/targets/0")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "theme": "accent1", "rgb": "#112233" } }""", "PSA1001", "/fill/rgb")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "gradient", "stops": [ { "position": 0, "color": "accent1" } ] } }""", "PSA1002", "/fill/stops")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "gradient", "stops": [ { "position": 0, "color": "accent1" }, { "position": 2, "color": "accent2" } ] } }""", "PSA1002", "/fill/stops/1/position")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "pattern", "preset": "stripes" } }""", "PSA1003", "/fill/preset")]
    [DataRow("""{ "op": "setFill", "targets": [ "@S" ], "fill": { "type": "picture", "image": "data:image/png;base64,AAAA" } }""", "PSA1004", "/fill/image")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}
