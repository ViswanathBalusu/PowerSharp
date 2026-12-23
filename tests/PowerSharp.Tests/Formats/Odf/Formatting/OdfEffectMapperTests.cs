// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Shadows, glow and soft edges (T23.07.05).</summary>
[TestClass]
public sealed class OdfEffectMapperTests
{
    private static EffectList? Read(OdfReadRun run, string properties)
    {
        return (EffectList?)OdfFormatRun.Read(run, properties).Format.Effects;
    }

    // A triangle of 3, 4 and 5 mm: its angle is atan(4 / 3) = 53.130102 degrees, or 3,187,806 units; the others are 180 and 360 degrees minus or plus it.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-172")]
    [DataRow("3mm", "4mm", 3_187_806)]
    [DataRow("-3mm", "4mm", 7_612_194)]
    [DataRow("-3mm", "-4mm", 13_987_806)]
    [DataRow("3mm", "-4mm", 18_412_194)]
    public void Shadows_GoInTheirQuadrant(string x, string y, int direction)
    {
        using var run = new OdfReadRun();
        OuterShadow shadow = Read(run, "draw:shadow=\"visible\" draw:shadow-offset-x=\"" + x + "\" draw:shadow-offset-y=\"" + y + "\"")!.OuterShadow!;
        Assert.AreEqual(new Length(180_000), shadow.Distance);
        Assert.AreEqual(new Angle(direction), shadow.Direction);
        Assert.IsFalse(shadow.RotateWithShape);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-172")]
    [DataRow("draw")]
    [DataRow("loext")]
    public void Shadows_HaveColorOpacityAndBlur(string prefix)
    {
        using var run = new OdfReadRun();
        OuterShadow shadow = Read(run, "draw:shadow=\"visible\" draw:shadow-color=\"#102030\" draw:shadow-opacity=\"60%\" " + prefix + ":shadow-blur=\"1mm\"")!.OuterShadow!;
        Assert.AreEqual(ColorSpec.FromSrgb(new Rgb24(0x10, 0x20, 0x30)).WithAlpha(new Ratio(60_000)), shadow.Color);
        Assert.AreEqual(new Length(36_000), shadow.BlurRadius);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-172")]
    [DataRow("draw:shadow=\"hidden\" draw:shadow-offset-x=\"3mm\"")]
    [DataRow("draw:shadow-offset-x=\"3mm\"")]
    public void HiddenShadows_AreNoEffects(string properties)
    {
        using var run = new OdfReadRun();
        Assert.IsNull(Read(run, properties));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-173")]
    public void GlowAndSoftEdges_AreExtensions()
    {
        const string Properties = "loext:glow-radius=\"2mm\" loext:glow-color=\"#ff0000\" loext:glow-transparency=\"40%\" loext:softedge-radius=\"1mm\"";
        using var on = new OdfReadRun();
        EffectList effects = Read(on, Properties)!;
        Assert.AreEqual(new Glow(ColorSpec.FromSrgb(new Rgb24(255, 0, 0)).WithAlpha(new Ratio(60_000)), new Length(72_000)), effects.Glow);
        Assert.AreEqual(new SoftEdge(new Length(36_000)), effects.SoftEdge);
        Assert.IsNull(effects.OuterShadow);
        using var off = new OdfReadRun(new OdpLoadOptions { ReadExtensions = false });
        Assert.IsNull(Read(off, Properties));
    }
}
