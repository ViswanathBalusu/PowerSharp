// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Effects;

[TestClass]
public sealed class SvgEffectRouterTests
{
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);

    private static readonly Effect s_shadow = new OuterShadowEffect(s_black, 4f, 3f, 0f);
    private static readonly Effect s_glow = new GlowEffect(s_black, SvgEffectParameters.SmallestFilteredGlow);

    private static SvgEffectRoute Route(Effect effect, SvgEffectsMode mode = SvgEffectsMode.Filters, SvgProfile profile = SvgProfile.Svg11, Matrix3x2? toPage = null, Paint? paint = null)
    {
        return new SvgEffectRouter(mode, profile).Route(EffectStack.Create([effect]), toPage ?? Matrix3x2.Identity, _ => paint ?? new SolidPaint(s_black));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void SimpleEffects_AreFilters()
    {
        Effect[] effects =
        [
            s_shadow,
            new InnerShadowEffect(s_black, 4f, 3f, 0f),
            s_glow,
            new SoftEdgeEffect(3f),
            new BlurEffect(3f, true),
        ];
        foreach (Effect effect in effects)
        {
            Assert.AreEqual(SvgEffectRoute.Filter, Route(effect), effect.Kind.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void ReflectionsAndScaledOrSkewedShadows_AreIslands()
    {
        Assert.AreEqual(SvgEffectRoute.Island, Route(new ReflectionEffect(1f, 1f, 0f, 0f, 1f, 2f, 0f, 0f)));
        Assert.AreEqual(SvgEffectRoute.Island, Route(new OuterShadowEffect(s_black, 4f, 3f, 0f, scaleX: 1.2f)));
        Assert.AreEqual(SvgEffectRoute.Island, Route(new OuterShadowEffect(s_black, 4f, 3f, 0f, skewX: 0.3f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    [DataRow(BlendMode.Multiply, SvgProfile.Svg11, true)]
    [DataRow(BlendMode.Overlay, SvgProfile.Svg11, false)]
    [DataRow(BlendMode.Overlay, SvgProfile.Svg2, true)]
    public void Overlays_AreFiltersForTheBlendModesOfTheProfile(BlendMode blend, SvgProfile profile, bool filter)
    {
        var overlay = new FillOverlayEffect(new PaintId(0), blend);
        Assert.AreEqual(filter ? SvgEffectRoute.Filter : SvgEffectRoute.Island, Route(overlay, profile: profile));
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    public void ASkewedSpaceAndAGradientOverlay_AreIslands()
    {
        Assert.AreEqual(SvgEffectRoute.Island, Route(s_glow, toPage: Matrix3x2.CreateScale(2f, 1f)));
        Assert.AreEqual(SvgEffectRoute.Filter, Route(s_glow, toPage: Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateScale(2f)));
        var gradient = new LinearGradientPaint(
            Vector2.Zero,
            Vector2.One,
            GradientStops.Create([new GradientStop(0f, s_black), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]));
        Assert.AreEqual(SvgEffectRoute.Island, Route(new FillOverlayEffect(new PaintId(0), BlendMode.Normal), paint: gradient));
    }

    [TestMethod]
    [Requirement("FR-SVG-045")]
    public void TheIslandMode_IslandsEveryEffect()
    {
        Assert.AreEqual(SvgEffectRoute.Island, Route(s_shadow, SvgEffectsMode.RasterIslands));
        Assert.AreEqual(SvgEffectRoute.None, new SvgEffectRouter(SvgEffectsMode.RasterIslands, SvgProfile.Svg11).Route(null, Matrix3x2.Identity, _ => new SolidPaint(s_black)));
    }

    [TestMethod]
    [Requirement("FR-SVG-045")]
    public void Dropping_ReportsEachKindOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var router = new SvgEffectRouter(SvgEffectsMode.Drop, SvgProfile.Svg11, reporter);
        var both = EffectStack.Create([s_shadow, s_glow]);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(SvgEffectRoute.None, router.Route(both, Matrix3x2.Identity, _ => new SolidPaint(s_black)));
        }

        _ = reporter.Complete();
        Assert.HasCount(2, sink.Diagnostics.Where(static d => d.Code.ToString() == "PS2904").ToList());
    }
}
