// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;
/// <summary>The operations <c>setTextBodyFormat</c> and <c>setAutofit</c> (FR-TXT-427, FR-TXT-428).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-427")]
[Requirement("FR-TXT-428")]
public sealed class TextBodyFormatOperationTests
{
    [TestMethod]
    public void BodyFormat_SavesTheBytesOfTheTypedCalls()
    {
        _ = TextOps.Same(
            """
            { "ops": [ { "op": "setTextBodyFormat", "target": "@B", "insets": { "left": "0.5in", "bottom": 0 }, "anchor": "bottom", "anchorCenter": true, "wrap": "none", "verticalType": "vertical270",
              "columns": 3, "columnSpacing": "18pt", "rtlColumns": true, "rotation": 15, "upright": true, "verticalOverflow": "clip", "horizontalOverflow": "clip",
              "warp": { "preset": "archUp", "adjustments": { "adj": 10800000 } } } ] }
            """,
            static deck =>
            {
                TextBodyProperties properties = TextOps.Body(deck).Properties;
                properties.InsetLeft = new Length(457_200);
                properties.InsetBottom = Length.Zero;
                properties.Anchor = TextAnchor.Bottom;
                properties.AnchorCenter = true;
                properties.Wrap = TextWrapping.None;
                properties.VerticalType = VerticalTextKind.Vertical270;
                properties.ColumnCount = 3;
                properties.ColumnSpacing = new Length(228_600);
                properties.RightToLeftColumns = true;
                properties.Rotation = Angle.FromDegrees(15);
                properties.Upright = true;
                properties.VerticalOverflow = TextVerticalOverflow.Clip;
                properties.HorizontalOverflow = TextHorizontalOverflow.Clip;
                properties.Warp = new TextWarp(TextWarpPreset.ArchUp, [new GeometryGuide("adj", new GuideFormula(GuideOperator.Value, GeometryValue.Of(10_800_000)))]);
            });
    }

    [TestMethod]
    public void WarpNull_RemovesTheWarp()
    {
        Presentation deck = TextOps.Deck();
        TextOps.Body(deck).Properties.Warp = new TextWarp(TextWarpPreset.Wave1, null);

        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, TextOps.Json("""{ "ops": [ { "op": "setTextBodyFormat", "target": "@B", "warp": null } ] }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors.Select(static error => error.Message)));
        Assert.IsNull(TextOps.Body(deck).Properties.Warp);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("normal")]
    [DataRow("shape")]
    public void Autofit_WithoutALayoutEngine_WritesTheValuesAndWarns(string mode)
    {
        ApplyResult result = TextOps.Same(
            "{ \"ops\": [ { \"op\": \"setAutofit\", \"target\": \"@B\", \"mode\": \"" + mode + "\"" + (mode == "normal" ? ", \"fontScale\": 62.5, \"lineSpacingReduction\": 20" : "") + " } ] }",
            deck => TextOps.Body(deck).Properties.Autofit = mode switch
            {
                "none" => new Autofit.None(),
                "normal" => new Autofit.Normal(Ratio.FromPercent(62.5), Ratio.FromPercent(20)),
                _ => new Autofit.Shape(),
            });

        Assert.AreEqual(mode == "none" ? "" : "PSA1110", string.Join(",", result.Operations[0].Diagnostics.Select(static diagnostic => diagnostic.Code)));
    }

    [TestMethod]
    public void Autofit_WithALayoutEngine_WritesWhatItMeasures()
    {
        var fit = new FakeTextFitService();
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "setAutofit", "target": "@B", "mode": "normal" } ] }""",
            static deck => TextOps.Body(deck).Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(80), Ratio.FromPercent(10)),
            new ApplyOptions { Layout = new LayoutServices { TextFit = fit } });

        Assert.IsEmpty(result.Operations[0].Diagnostics);
        Assert.IsInstanceOfType<PowerSharp.Shapes.AutoShape>(fit.Measured);
    }

    [TestMethod]
    public void Autofit_WithRecomputeFalse_DoesNotMeasure()
    {
        var fit = new FakeTextFitService();
        ApplyResult result = TextOps.Same(
            """{ "ops": [ { "op": "setAutofit", "target": "@B", "mode": "normal", "fontScale": 90, "recompute": false } ] }""",
            static deck => TextOps.Body(deck).Properties.Autofit = new Autofit.Normal(Ratio.FromPercent(90), null),
            new ApplyOptions { Layout = new LayoutServices { TextFit = fit } });

        Assert.IsEmpty(result.Operations[0].Diagnostics);
        Assert.IsNull(fit.Measured);
    }

    [TestMethod]
    public void WrongRequests_SayWhatToDo()
    {
        _ = TextOps.Error("""{ "ops": [ { "op": "setTextBodyFormat", "target": "@B" } ] }""", "PSA3805");
        _ = TextOps.TypedError("""{ "ops": [ { "op": "setTextBodyFormat", "target": "@B", "insets": { "top": "-1pt" } } ] }""", "PSA3806");
        _ = TextOps.TypedError("""{ "ops": [ { "op": "setTextBodyFormat", "target": "@B", "warp": { "preset": "wave1", "adjustments": { "size": 1 } } } ] }""", "PSA3806");
        _ = TextOps.Error("""{ "ops": [ { "op": "setTextBodyFormat", "target": "@S", "columns": 2 } ] }""", "PSA3804", "/target");
        _ = TextOps.Error("""{ "ops": [ { "op": "setAutofit", "target": "@B", "mode": "shape", "fontScale": 90 } ] }""", "PSA3805", "/fontScale");
    }

    [TestMethod]
    public void ATableCell_IsRefusedWithTheOperationsToUse()
    {
        (Presentation deck, PowerSharp.Tables.Table table) = Tables.TableOps.Deck();
        ApplyResult result = TextOps.Kit.Engine.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setAutofit\", \"target\": \"" + ElementRef.Of(table) + "/cell:r0c0\", \"mode\": \"normal\" } ] }");

        Assert.AreEqual("PSA3804", result.Errors.Single().Code);
        StringAssert.Contains(result.Errors[0].Hint, "autoFitTable", StringComparison.Ordinal);
    }

    private sealed class FakeTextFitService : ITextFitService
    {
        public ModelNode? Measured { get; private set; }

        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            Measured = textOwner;
            return new TextFitMeasurement(true, Ratio.FromPercent(80), Ratio.FromPercent(10), new Length(914_400));
        }
    }
}
