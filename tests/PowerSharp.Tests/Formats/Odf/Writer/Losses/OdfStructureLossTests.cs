// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Transitions;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Odf.Writer.Losses;

/// <summary>What the structure of a presentation loses in ODF (T23.18.04, FR-ODP-409 to FR-ODP-416): one fixture for each rule.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-415")]
public sealed class OdfStructureLossTests
{
    private static readonly Rect2D s_bounds = new(Length.FromCentimeters(1), Length.FromCentimeters(1), Length.FromCentimeters(4), Length.FromCentimeters(3));

    private static ConversionReport Save(Action<Presentation> change, OdpSaveOptions? options, out Presentation loaded)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        change(presentation);
        var collector = new ConversionReportCollector();
        var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = (options ?? new OdpSaveOptions { Extensions = OdfExtensions.None }) with { ReportCollector = collector } });
        stream.Position = 0;
        loaded = Presentation.Load(stream);
        return collector.Report!;
    }

    private static ConversionLoss Loses(string code, Action<Presentation> change, OdpSaveOptions? options = null)
    {
        ConversionReport plain = Save(static _ => { }, options, out Presentation first);
        first.Dispose();
        Assert.IsFalse(plain.Losses.Any(loss => loss.Code == code), "without the feature: " + plain.ToJson());
        ConversionReport report = Save(change, options, out Presentation second);
        second.Dispose();
        return report.Losses.FirstOrDefault(loss => loss.Code == code) ?? throw new AssertFailedException(code + " is not in " + report.ToJson());
    }

    [TestMethod]
    [Requirement("FR-ODP-409")]
    public void TableStyle_WithDirectOnly_IsPS2351()
    {
        ConversionLoss loss = Loses(
            "PS2351",
            static presentation => presentation.Slides[0].Shapes.Shapes.AddTable(2, 2, s_bounds),
            new OdpSaveOptions { TableStyles = TableStyleOutput.DirectOnly });

        Assert.AreEqual(LossSeverity.Info, loss.Severity);
    }

    [TestMethod]
    [Requirement("FR-ODP-416")]
    public void SensitivityLabel_BecomesCustomProperties_IsPS2364()
    {
        var label = Guid.Parse("b1f0f0a0-5a44-4c44-9a7e-6f1f6d0c3f11");
        var site = Guid.Parse("a2f0f0a0-5a44-4c44-9a7e-6f1f6d0c3f22");

        ConversionReport report = Save(presentation => presentation.Security.SensitivityLabels.Set(label, site, LabelAssignmentMethod.Standard), null, out Presentation loaded);
        using (loaded)
        {
            Assert.IsTrue(report.Losses.Any(static loss => loss is { Code: "PS2364", Severity: LossSeverity.Info }), report.ToJson());
            Assert.AreEqual(label, loaded.Security.SensitivityLabels.Single().Id);
            Assert.AreEqual(site, loaded.Security.SensitivityLabels.Single().SiteId);
        }
    }

    [TestMethod]
    public void WriteProtection_IsReported()
    {
        ConversionReport report = Save(static presentation => presentation.Security.SetWriteProtection(SecretValue.FromChars("secret")), null, out Presentation loaded);
        loaded.Dispose();

        ConversionLoss loss = report.Losses.Single(static loss => loss.Feature == "security.writeProtection");
        Assert.AreEqual("PS2305", loss.Code);
        Assert.AreEqual(LossSeverity.Minor, loss.Severity);
    }

    [TestMethod]
    public void UnusedLayouts_AreReportedAndTemplatesKeepThem()
    {
        ConversionReport report = Save(static _ => { }, null, out Presentation loaded);
        loaded.Dispose();
        ConversionLoss loss = report.Losses.Single(static loss => loss.Feature == "layout.unused");

        Assert.IsGreaterThan(1, loss.Occurrences);

        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var collector = new ConversionReportCollector();
        presentation.Save(Stream.Null, DocumentFormat.Otp, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });
        Assert.IsFalse(collector.Report!.Losses.Any(static loss => loss.Feature == "layout.unused"));
    }

    [TestMethod]
    [Requirement("FR-ODP-411")]
    public void AnimationAndTransition_WithoutAnEquivalent_ArePS2354AndPS2355()
    {
        ConversionLoss transition = Loses("PS2355", static presentation => presentation.Slides[0].GetOrCreateTransition().Set(TransitionKind.Airplane));
        Assert.AreEqual(LossSeverity.Minor, transition.Severity);

        ConversionLoss animation = Loses(
            "PS2354",
            static presentation =>
            {
                Slide slide = presentation.Slides[0];
                AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_bounds);
                foreach (EffectPreset preset in EffectPresets.All.Where(static preset => preset.Template is not null && preset.Key.Class is EffectClass.Entrance or EffectClass.Emphasis))
                {
                    _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, preset.Key, EffectTrigger.OnClick);
                }
            });
        Assert.AreEqual(LossSeverity.Minor, animation.Severity);
    }

    [TestMethod]
    [Requirement("FR-ODP-415")]
    public void PlaceholderType_WithoutAClass_IsPS2360()
    {
        ConversionLoss loss = Loses(
            "PS2360",
            static presentation =>
            {
                AutoShape shape = presentation.Slides[0].Shapes.Shapes.AddTextBox(s_bounds, "clip");
                shape.Placeholder = new Placeholder(PlaceholderType.ClipArt);
            });

        Assert.AreEqual(ConversionLossKind.Approximated, loss.Kind);
    }

    [TestMethod]
    [Requirement("FR-ODP-416")]
    public void SignaturesOfTheSource_ArePS2363()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        presentation.Security.Signatures.Add(new SignatureRequest(TestSignatureBuilder.RsaCertificate));
        using var signed = new MemoryStream();
        presentation.Save(signed, DocumentFormat.Pptx);
        signed.Position = 0;
        using var loaded = Presentation.Load(signed);
        var collector = new ConversionReportCollector();

        loaded.Save(Stream.Null, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });

        ConversionLoss loss = collector.Report!.Losses.Single(static loss => loss.Code == "PS2363");
        Assert.AreEqual(LossSeverity.Major, loss.Severity);
        Assert.AreEqual("signature", loss.Feature);
    }

    [TestMethod]
    [Requirement("FR-ODP-413")]
    public void VbaProject_IsPS2358()
    {
        Assert.AreEqual(LossSeverity.Major, Loses("PS2358", static presentation => presentation.VbaProject = new VbaProject("Deck")).Severity);
    }

    [TestMethod]
    public void ClickAction_OnAMacro_IsReported()
    {
        ConversionReport report = Save(
            static presentation =>
            {
                AutoShape shape = presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_bounds);
                shape.ClickAction = Hyperlink.RunMacro("Main");
            },
            null,
            out Presentation loaded);
        loaded.Dispose();

        Assert.IsTrue(report.Losses.Any(static loss => loss.Code == "PS2361"), report.ToJson());
    }
}
