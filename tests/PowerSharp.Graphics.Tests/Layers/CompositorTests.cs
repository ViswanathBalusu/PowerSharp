// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Layers.Reference;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Layers;

// FR-DLS-047: the reference compositor applies the blend mode and then the operator with the W3C general formula on premultiplied
// colors. The expected values below are computed by hand from the formulas of W3C Compositing and Blending Level 1.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-042")]
[Requirement("FR-DLS-047")]
public sealed class CompositorTests
{
    private const double Tolerance = 1e-12;

    // Straight (1, 0.5, 0) at alpha 0.75, and straight (0, 0.5, 1) at alpha 0.25: every product is a dyadic fraction.
    private static readonly PremultipliedColorD s_source = new(0.75, 0.375, 0.0, 0.75);
    private static readonly PremultipliedColorD s_backdrop = new(0.0, 0.125, 0.25, 0.25);

    private static readonly PremultipliedColorD s_clear = PremultipliedColorD.Transparent;
    private static readonly PremultipliedColorD s_opaqueSource = new(1.0, 0.5, 0.0, 1.0);
    private static readonly PremultipliedColorD s_opaqueBackdrop = new(0.25, 0.5, 0.75, 1.0);

    private static void AreClose(PremultipliedColorD expected, PremultipliedColorD actual, string message = "")
    {
        Assert.AreEqual(expected.R, actual.R, Tolerance, "R " + message);
        Assert.AreEqual(expected.G, actual.G, Tolerance, "G " + message);
        Assert.AreEqual(expected.B, actual.B, Tolerance, "B " + message);
        Assert.AreEqual(expected.A, actual.A, Tolerance, "A " + message);
    }

    // ------------------------------------------------------------------ the operators

    public static IEnumerable<object[]> OperatorCases()
    {
        // Source (0.75, 0.375, 0, 0.75) and backdrop (0, 0.125, 0.25, 0.25), Normal blend.
        yield return [CompositeOperator.SourceOver, 0.75, 0.40625, 0.0625, 0.8125];
        yield return [CompositeOperator.Clear, 0.0, 0.0, 0.0, 0.0];
        yield return [CompositeOperator.Copy, 0.75, 0.375, 0.0, 0.75];
        yield return [CompositeOperator.Destination, 0.0, 0.125, 0.25, 0.25];
        yield return [CompositeOperator.DestinationOver, 0.5625, 0.40625, 0.25, 0.8125];
        yield return [CompositeOperator.SourceIn, 0.1875, 0.09375, 0.0, 0.1875];
        yield return [CompositeOperator.DestinationIn, 0.0, 0.09375, 0.1875, 0.1875];
        yield return [CompositeOperator.SourceOut, 0.5625, 0.28125, 0.0, 0.5625];
        yield return [CompositeOperator.DestinationOut, 0.0, 0.03125, 0.0625, 0.0625];
        yield return [CompositeOperator.SourceAtop, 0.1875, 0.125, 0.0625, 0.25];
        yield return [CompositeOperator.DestinationAtop, 0.5625, 0.375, 0.1875, 0.75];
        yield return [CompositeOperator.Xor, 0.5625, 0.3125, 0.0625, 0.625];
        yield return [CompositeOperator.PlusLighter, 0.75, 0.5, 0.25, 1.0];
    }

    [TestMethod]
    [DynamicData(nameof(OperatorCases))]
    public void Operator_OnAPartiallyCoveredPair_GivesTheHandComputedResult(CompositeOperator op, double r, double g, double b, double a)
    {
        PremultipliedColorD actual = Compositor.Composite(s_source, s_backdrop, BlendMode.Normal, op);

        AreClose(new PremultipliedColorD(r, g, b, a), actual, op.ToString());
    }

    [TestMethod]
    public void OperatorCases_CoverEveryOperatorOnce()
    {
        CompositeOperator[] covered = OperatorCases().Select(static row => (CompositeOperator)row[0]).Order().ToArray();

        CollectionAssert.AreEqual(Enum.GetValues<CompositeOperator>(), covered);
    }

    [TestMethod]
    public void PlusLighter_ClampsTheSumToOne()
    {
        var source = new PremultipliedColorD(1.0, 0.5, 0.0, 1.0);
        var backdrop = new PremultipliedColorD(0.25, 0.5, 0.25, 0.5);

        PremultipliedColorD actual = Compositor.Composite(source, backdrop, BlendMode.Normal, CompositeOperator.PlusLighter);

        AreClose(new PremultipliedColorD(1.0, 1.0, 0.25, 1.0), actual);
    }

    // The factors of the W3C table at the four corners of (alpha_s, alpha_b): Fa then Fb.
    public static IEnumerable<object[]> FactorCases()
    {
        // alpha_s, alpha_b:        (0,0)         (0,1)         (1,0)         (1,1)
        yield return [CompositeOperator.SourceOver, new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 0.0, 1.0, 0.0 }];
        yield return [CompositeOperator.Clear, new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 }];
        yield return [CompositeOperator.Copy, new[] { 1.0, 0.0, 1.0, 0.0, 1.0, 0.0, 1.0, 0.0 }];
        yield return [CompositeOperator.Destination, new[] { 0.0, 1.0, 0.0, 1.0, 0.0, 1.0, 0.0, 1.0 }];
        yield return [CompositeOperator.DestinationOver, new[] { 1.0, 1.0, 0.0, 1.0, 1.0, 1.0, 0.0, 1.0 }];
        yield return [CompositeOperator.SourceIn, new[] { 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0 }];
        yield return [CompositeOperator.DestinationIn, new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 1.0, 0.0, 1.0 }];
        yield return [CompositeOperator.SourceOut, new[] { 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0 }];
        yield return [CompositeOperator.DestinationOut, new[] { 0.0, 1.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0 }];
        yield return [CompositeOperator.SourceAtop, new[] { 0.0, 1.0, 1.0, 1.0, 0.0, 0.0, 1.0, 0.0 }];
        yield return [CompositeOperator.DestinationAtop, new[] { 1.0, 0.0, 0.0, 0.0, 1.0, 1.0, 0.0, 1.0 }];
        yield return [CompositeOperator.Xor, new[] { 1.0, 1.0, 0.0, 1.0, 1.0, 0.0, 0.0, 0.0 }];
        yield return [CompositeOperator.PlusLighter, new[] { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 }];
    }

    [TestMethod]
    [DynamicData(nameof(FactorCases))]
    public void Factors_AtTheAlphaCorners_MatchTheW3CTable(CompositeOperator op, double[] expected)
    {
        double[] alphas = [0.0, 0.0, 0.0, 1.0, 1.0, 0.0, 1.0, 1.0];
        for (int i = 0; i < 4; i++)
        {
            (double fa, double fb) = Compositor.Factors(op, alphas[2 * i], alphas[(2 * i) + 1]);

            Assert.AreEqual(expected[2 * i], fa, $"{op} Fa at alphas {alphas[2 * i]}, {alphas[(2 * i) + 1]}");
            Assert.AreEqual(expected[(2 * i) + 1], fb, $"{op} Fb at alphas {alphas[2 * i]}, {alphas[(2 * i) + 1]}");
        }
    }

    [TestMethod]
    public void Operators_OnOpaqueAndTransparentCorners_SelectSourceBackdropOrNothing()
    {
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            // Transparent over transparent is always transparent.
            AreClose(s_clear, Compositor.Composite(s_clear, s_clear, BlendMode.Normal, op), op + " clear/clear");

            (double fa, double fb) = Compositor.Factors(op, 1.0, 1.0);
            PremultipliedColorD both = Compositor.Composite(s_opaqueSource, s_opaqueBackdrop, BlendMode.Normal, op);
            double expectedR = op == CompositeOperator.PlusLighter ? 1.0 : (fa * 1.0) + (fb * 0.25);
            Assert.AreEqual(expectedR, both.R, Tolerance, op + " opaque/opaque");
            Assert.AreEqual(Math.Min(1.0, fa + fb), both.A, Tolerance, op + " opaque/opaque alpha");
        }
    }

    [TestMethod]
    public void SourceOver_OfAnOpaqueSource_ReplacesTheBackdropAndOfATransparentOneKeepsIt()
    {
        AreClose(s_opaqueSource, Compositor.Composite(s_opaqueSource, s_opaqueBackdrop, BlendMode.Normal, CompositeOperator.SourceOver));
        AreClose(s_backdrop, Compositor.Composite(s_clear, s_backdrop, BlendMode.Normal, CompositeOperator.SourceOver));
        AreClose(s_source, Compositor.Composite(s_source, s_clear, BlendMode.Normal, CompositeOperator.SourceOver));
    }

    // ------------------------------------------------------------------ separable blend modes (opaque, so the result is B(Cb, Cs))

    public static IEnumerable<object[]> SeparableCases()
    {
        // mode, backdrop channel, source channel, expected
        yield return [BlendMode.Normal, 0.25, 0.75, 0.75];
        yield return [BlendMode.Multiply, 0.5, 0.5, 0.25];
        yield return [BlendMode.Multiply, 0.75, 0.25, 0.1875];
        yield return [BlendMode.Screen, 0.5, 0.5, 0.75];
        yield return [BlendMode.Screen, 0.25, 0.5, 0.625];
        yield return [BlendMode.Overlay, 0.25, 0.5, 0.25];
        yield return [BlendMode.Overlay, 0.75, 0.25, 0.625];
        yield return [BlendMode.Darken, 0.25, 0.75, 0.25];
        yield return [BlendMode.Lighten, 0.25, 0.75, 0.75];
        yield return [BlendMode.ColorDodge, 0.25, 0.5, 0.5];
        yield return [BlendMode.ColorDodge, 0.0, 1.0, 0.0];
        yield return [BlendMode.ColorDodge, 0.5, 1.0, 1.0];
        yield return [BlendMode.ColorDodge, 0.75, 0.5, 1.0];
        yield return [BlendMode.ColorBurn, 0.75, 0.5, 0.5];
        yield return [BlendMode.ColorBurn, 1.0, 0.0, 1.0];
        yield return [BlendMode.ColorBurn, 0.5, 0.0, 0.0];
        yield return [BlendMode.ColorBurn, 0.25, 0.5, 0.0];
        yield return [BlendMode.HardLight, 0.5, 0.25, 0.25];
        yield return [BlendMode.HardLight, 0.25, 0.75, 0.625];
        yield return [BlendMode.SoftLight, 0.5, 0.25, 0.375];
        yield return [BlendMode.SoftLight, 0.25, 0.75, 0.375];
        yield return [BlendMode.SoftLight, 0.36, 1.0, 0.6];
        yield return [BlendMode.SoftLight, 0.5, 0.5, 0.5];
        yield return [BlendMode.Difference, 0.25, 0.75, 0.5];
        yield return [BlendMode.Exclusion, 0.5, 0.5, 0.5];
        yield return [BlendMode.Exclusion, 0.25, 0.75, 0.625];
    }

    [TestMethod]
    [DynamicData(nameof(SeparableCases))]
    public void SeparableBlend_OfOpaqueColors_GivesTheBlendFunction(BlendMode mode, double backdrop, double source, double expected)
    {
        var s = new PremultipliedColorD(source, source, source, 1.0);
        var b = new PremultipliedColorD(backdrop, backdrop, backdrop, 1.0);

        PremultipliedColorD actual = Compositor.Composite(s, b, mode, CompositeOperator.SourceOver);

        AreClose(new PremultipliedColorD(expected, expected, expected, 1.0), actual, $"{mode} cb={backdrop} cs={source}");
    }

    [TestMethod]
    public void SeparableCases_CoverEverySeparableModeAtLeastOnce()
    {
        BlendMode[] covered = SeparableCases().Select(static row => (BlendMode)row[0]).Distinct().Order().ToArray();

        CollectionAssert.AreEqual(Enum.GetValues<BlendMode>().Where(static mode => mode < BlendMode.Hue).ToArray(), covered);
    }

    // ------------------------------------------------------------------ non-separable blend modes

    [TestMethod]
    public void Color_TakesTheHueAndSaturationOfTheSourceAndTheLuminosityOfTheBackdrop()
    {
        // Cs = red, Cb = blue (luminosity 0.11): SetLum moves red to (0.81, -0.19, -0.19) and ClipColor pulls it back to luminosity 0.11.
        PremultipliedColorD actual = Compositor.Composite(new PremultipliedColorD(1.0, 0.0, 0.0, 1.0), new PremultipliedColorD(0.0, 0.0, 1.0, 1.0), BlendMode.Color, CompositeOperator.SourceOver);

        AreClose(new PremultipliedColorD(0.11 + (0.7 * 0.11 / 0.3), 0.0, 0.0, 1.0), actual);
    }

    [TestMethod]
    public void Luminosity_TakesTheLuminosityOfTheSourceAndTheColorOfTheBackdrop()
    {
        // Cs = red (luminosity 0.3), Cb = blue: (0.19, 0.19, 1.19) is clipped at the top with L = 0.3, x = 1.19.
        PremultipliedColorD actual = Compositor.Composite(new PremultipliedColorD(1.0, 0.0, 0.0, 1.0), new PremultipliedColorD(0.0, 0.0, 1.0, 1.0), BlendMode.Luminosity, CompositeOperator.SourceOver);

        double red = 0.3 + ((0.19 - 0.3) * 0.7 / 0.89);
        AreClose(new PremultipliedColorD(red, red, 1.0, 1.0), actual);
    }

    [TestMethod]
    public void Hue_TakesTheHueOfTheSourceAndTheSaturationAndLuminosityOfTheBackdrop()
    {
        // Cb = (0.25, 0.25, 0.75): saturation 0.5, luminosity 0.305. Cs = red: SetSat gives (0.5, 0, 0), SetLum adds 0.155.
        PremultipliedColorD red = Compositor.Composite(new PremultipliedColorD(1.0, 0.0, 0.0, 1.0), new PremultipliedColorD(0.25, 0.25, 0.75, 1.0), BlendMode.Hue, CompositeOperator.SourceOver);
        AreClose(new PremultipliedColorD(0.655, 0.155, 0.155, 1.0), red);

        // A middle component is scaled: Cs = (1, 0.5, 0) becomes (0.5, 0.25, 0), then +0.0075.
        PremultipliedColorD orange = Compositor.Composite(new PremultipliedColorD(1.0, 0.5, 0.0, 1.0), new PremultipliedColorD(0.25, 0.25, 0.75, 1.0), BlendMode.Hue, CompositeOperator.SourceOver);
        AreClose(new PremultipliedColorD(0.5075, 0.2575, 0.0075, 1.0), orange);
    }

    [TestMethod]
    public void Hue_OfAGraySource_HasNoSaturationAndGivesAGrayOfTheBackdropLuminosity()
    {
        PremultipliedColorD actual = Compositor.Composite(new PremultipliedColorD(0.5, 0.5, 0.5, 1.0), new PremultipliedColorD(0.0, 0.0, 1.0, 1.0), BlendMode.Hue, CompositeOperator.SourceOver);

        AreClose(new PremultipliedColorD(0.11, 0.11, 0.11, 1.0), actual);
    }

    [TestMethod]
    public void Saturation_TakesTheSaturationOfTheSourceAndTheHueAndLuminosityOfTheBackdrop()
    {
        // Cs = (0.25, 0.25, 0.75): saturation 0.5. Cb = red (luminosity 0.3): SetSat gives (0.5, 0, 0), SetLum adds 0.15.
        PremultipliedColorD actual = Compositor.Composite(new PremultipliedColorD(0.25, 0.25, 0.75, 1.0), new PremultipliedColorD(1.0, 0.0, 0.0, 1.0), BlendMode.Saturation, CompositeOperator.SourceOver);

        AreClose(new PremultipliedColorD(0.65, 0.15, 0.15, 1.0), actual);
    }

    [TestMethod]
    public void NonSeparableModes_OfEqualOpaqueColors_AreTheColorItself()
    {
        foreach (BlendMode mode in new[] { BlendMode.Color, BlendMode.Luminosity })
        {
            var color = new PremultipliedColorD(0.2, 0.6, 0.4, 1.0);

            AreClose(color, Compositor.Composite(color, color, mode, CompositeOperator.SourceOver), mode.ToString());
        }
    }

    // ------------------------------------------------------------------ blending with partial alpha

    [TestMethod]
    public void Blend_WithPartialAlpha_MixesTheSourceWithTheBlendByTheBackdropAlpha()
    {
        // Cs = (1, 0.5, 0) at 0.5, Cb = (0.5, 0.5, 1) at 0.5, Multiply: B = (0.5, 0.25, 0); Cs' = 0.5 Cs + 0.5 B = (0.75, 0.375, 0).
        // co = 0.5 Cs' + 0.5 (1 - 0.5) Cb = (0.375, 0.1875, 0) + (0.125, 0.125, 0.25).
        var source = new PremultipliedColorD(0.5, 0.25, 0.0, 0.5);
        var backdrop = new PremultipliedColorD(0.25, 0.25, 0.5, 0.5);

        PremultipliedColorD actual = Compositor.Composite(source, backdrop, BlendMode.Multiply, CompositeOperator.SourceOver);

        AreClose(new PremultipliedColorD(0.5, 0.3125, 0.25, 0.75), actual);
    }

    [TestMethod]
    public void Blend_FeedsTheOperator_SoSourceInKeepsTheBlendedColor()
    {
        // The same pair with SourceIn: Fa = alpha_b = 0.5 and no backdrop term, so the result is 0.5 * alpha_s * Cs'.
        var source = new PremultipliedColorD(0.5, 0.25, 0.0, 0.5);
        var backdrop = new PremultipliedColorD(0.25, 0.25, 0.5, 0.5);

        PremultipliedColorD actual = Compositor.Composite(source, backdrop, BlendMode.Multiply, CompositeOperator.SourceIn);

        AreClose(new PremultipliedColorD(0.5 * 0.375, 0.5 * 0.1875, 0.0, 0.25), actual);
    }

    [TestMethod]
    public void Blend_OverATransparentBackdrop_LeavesTheSourceUnchangedForEveryMode()
    {
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            AreClose(s_source, Compositor.Composite(s_source, s_clear, mode, CompositeOperator.SourceOver), mode.ToString());
            AreClose(s_source, Compositor.Composite(s_source, s_clear, mode, CompositeOperator.Copy), mode + " copy");
        }
    }

    [TestMethod]
    public void Blend_OfATransparentSource_LeavesTheBackdropUnderSourceOverForEveryMode()
    {
        foreach (BlendMode mode in Enum.GetValues<BlendMode>())
        {
            AreClose(s_backdrop, Compositor.Composite(s_clear, s_backdrop, mode, CompositeOperator.SourceOver), mode.ToString());
        }
    }

    [TestMethod]
    public void Opacity_ScalesTheSourceBeforeBlendingAndCompositing()
    {
        PremultipliedColorD scaled = Compositor.Composite(s_opaqueSource, s_backdrop, 0.5, BlendMode.Screen, CompositeOperator.SourceOver);
        PremultipliedColorD byHand = Compositor.Composite(new PremultipliedColorD(0.5, 0.25, 0.0, 0.5), s_backdrop, BlendMode.Screen, CompositeOperator.SourceOver);

        AreClose(byHand, scaled);
        AreClose(s_backdrop, Compositor.Composite(s_opaqueSource, s_backdrop, 0.0, BlendMode.Normal, CompositeOperator.SourceOver));
        AreClose(s_opaqueSource, Compositor.Composite(s_opaqueSource, s_backdrop, 1.0, BlendMode.Normal, CompositeOperator.SourceOver));
    }

    // ------------------------------------------------------------------ identities and algebraic properties

    private static double Channel(Random random)
    {
        return random.Next(6) switch { 0 => 0.0, 1 => 1.0, _ => random.NextDouble() };
    }

    private static PremultipliedColorD RandomColor(Random random)
    {
        // Edge values are drawn often: alpha 0 and 1, and channels 0 and 1.
        double alpha = random.Next(5) switch { 0 => 0.0, 1 => 1.0, _ => random.NextDouble() };
        return new PremultipliedColorD(Channel(random) * alpha, Channel(random) * alpha, Channel(random) * alpha, alpha);
    }

    [TestMethod]
    public void Destination_ReturnsTheBackdropForEverySourceAndBlend()
    {
        var random = new Random(4701);
        for (int i = 0; i < 200; i++)
        {
            PremultipliedColorD source = RandomColor(random);
            PremultipliedColorD backdrop = RandomColor(random);
            var mode = (BlendMode)random.Next(16);

            Assert.AreEqual(backdrop, Compositor.Composite(source, backdrop, mode, CompositeOperator.Destination));
        }
    }

    [TestMethod]
    public void CopyWithNormalBlend_ReturnsTheSourceAndClearReturnsTransparent()
    {
        var random = new Random(4702);
        for (int i = 0; i < 200; i++)
        {
            PremultipliedColorD source = RandomColor(random);
            PremultipliedColorD backdrop = RandomColor(random);

            Assert.AreEqual(source, Compositor.Composite(source, backdrop, BlendMode.Normal, CompositeOperator.Copy));
            Assert.AreEqual(PremultipliedColorD.Transparent, Compositor.Composite(source, backdrop, BlendMode.Normal, CompositeOperator.Clear));
        }
    }

    [TestMethod]
    public void SourceOver_WithNormalBlend_IsAssociative()
    {
        var random = new Random(4703);
        for (int i = 0; i < 500; i++)
        {
            PremultipliedColorD a = RandomColor(random);
            PremultipliedColorD b = RandomColor(random);
            PremultipliedColorD c = RandomColor(random);

            PremultipliedColorD left = Compositor.Composite(Compositor.Composite(a, b, BlendMode.Normal, CompositeOperator.SourceOver), c, BlendMode.Normal, CompositeOperator.SourceOver);
            PremultipliedColorD right = Compositor.Composite(a, Compositor.Composite(b, c, BlendMode.Normal, CompositeOperator.SourceOver), BlendMode.Normal, CompositeOperator.SourceOver);

            AreClose(left, right, $"case {i}");
        }
    }

    [TestMethod]
    public void SourceOver_WithTheTransparentColor_IsTheIdentityOnBothSides()
    {
        var random = new Random(4704);
        for (int i = 0; i < 100; i++)
        {
            PremultipliedColorD color = RandomColor(random);

            AreClose(color, Compositor.Composite(color, s_clear, BlendMode.Normal, CompositeOperator.SourceOver));
            AreClose(color, Compositor.Composite(s_clear, color, BlendMode.Normal, CompositeOperator.SourceOver));
        }
    }

    [TestMethod]
    public void PlusLighter_IsCommutativeAndAssociative()
    {
        var random = new Random(4705);
        for (int i = 0; i < 300; i++)
        {
            PremultipliedColorD a = RandomColor(random);
            PremultipliedColorD b = RandomColor(random);
            PremultipliedColorD c = RandomColor(random);

            AreClose(
                Compositor.Composite(a, b, BlendMode.Normal, CompositeOperator.PlusLighter),
                Compositor.Composite(b, a, BlendMode.Normal, CompositeOperator.PlusLighter),
                $"commutative {i}");
            AreClose(
                Compositor.Composite(Compositor.Composite(a, b, BlendMode.Normal, CompositeOperator.PlusLighter), c, BlendMode.Normal, CompositeOperator.PlusLighter),
                Compositor.Composite(a, Compositor.Composite(b, c, BlendMode.Normal, CompositeOperator.PlusLighter), BlendMode.Normal, CompositeOperator.PlusLighter),
                $"associative {i}");
        }
    }

    [TestMethod]
    public void Xor_IsCommutative()
    {
        var random = new Random(4706);
        for (int i = 0; i < 300; i++)
        {
            PremultipliedColorD a = RandomColor(random);
            PremultipliedColorD b = RandomColor(random);

            AreClose(
                Compositor.Composite(a, b, BlendMode.Normal, CompositeOperator.Xor),
                Compositor.Composite(b, a, BlendMode.Normal, CompositeOperator.Xor),
                $"case {i}");
        }
    }

    // Exchanging source and backdrop exchanges an operator with its dual.
    public static IEnumerable<object[]> Duals()
    {
        yield return [CompositeOperator.SourceOver, CompositeOperator.DestinationOver];
        yield return [CompositeOperator.SourceIn, CompositeOperator.DestinationIn];
        yield return [CompositeOperator.SourceOut, CompositeOperator.DestinationOut];
        yield return [CompositeOperator.SourceAtop, CompositeOperator.DestinationAtop];
        yield return [CompositeOperator.Copy, CompositeOperator.Destination];
        yield return [CompositeOperator.Xor, CompositeOperator.Xor];
        yield return [CompositeOperator.Clear, CompositeOperator.Clear];
        yield return [CompositeOperator.PlusLighter, CompositeOperator.PlusLighter];
    }

    [TestMethod]
    [DynamicData(nameof(Duals))]
    public void Operator_WithSourceAndBackdropExchanged_IsItsDual(CompositeOperator op, CompositeOperator dual)
    {
        var random = new Random(4707);
        for (int i = 0; i < 200; i++)
        {
            PremultipliedColorD a = RandomColor(random);
            PremultipliedColorD b = RandomColor(random);

            AreClose(
                Compositor.Composite(a, b, BlendMode.Normal, op),
                Compositor.Composite(b, a, BlendMode.Normal, dual),
                $"{op} case {i}");
        }
    }

    [TestMethod]
    public void Results_ForEveryOperatorAndBlend_StayPremultipliedAndInRange()
    {
        var random = new Random(4708);
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            foreach (BlendMode mode in Enum.GetValues<BlendMode>())
            {
                for (int i = 0; i < 40; i++)
                {
                    PremultipliedColorD result = Compositor.Composite(RandomColor(random), RandomColor(random), mode, op);

                    Assert.IsTrue(result.A >= 0.0 && result.A <= 1.0 + 1e-12, $"{op} {mode} alpha {result.A}");
                    Assert.IsTrue(result.R >= -1e-12 && result.R <= result.A + 1e-12, $"{op} {mode} R {result.R} alpha {result.A}");
                    Assert.IsTrue(result.G >= -1e-12 && result.G <= result.A + 1e-12, $"{op} {mode} G {result.G} alpha {result.A}");
                    Assert.IsTrue(result.B >= -1e-12 && result.B <= result.A + 1e-12, $"{op} {mode} B {result.B} alpha {result.A}");
                }
            }
        }
    }

    [TestMethod]
    public void Compositing_IsDeterministic_BitForBit()
    {
        var random = new Random(4709);
        for (int i = 0; i < 100; i++)
        {
            PremultipliedColorD source = RandomColor(random);
            PremultipliedColorD backdrop = RandomColor(random);
            var mode = (BlendMode)random.Next(16);
            var op = (CompositeOperator)random.Next(13);

            PremultipliedColorD first = Compositor.Composite(source, backdrop, mode, op);
            PremultipliedColorD second = Compositor.Composite(source, backdrop, mode, op);

            Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.R), BitConverter.DoubleToInt64Bits(second.R));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.G), BitConverter.DoubleToInt64Bits(second.G));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.B), BitConverter.DoubleToInt64Bits(second.B));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(first.A), BitConverter.DoubleToInt64Bits(second.A));
        }
    }

    // ------------------------------------------------------------------ opacity-0 layers and the single-precision overload

    [TestMethod]
    public void KeepsBackdropWhereSourceIsTransparent_AgreesWithTheCompositor()
    {
        var backdrop = new PremultipliedColorD(0.25, 0.125, 0.5, 0.5);
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            PremultipliedColorD result = Compositor.Composite(s_clear, backdrop, BlendMode.Normal, op);

            Assert.AreEqual(backdrop == result, Compositor.KeepsBackdropWhereSourceIsTransparent(op), op.ToString());
        }
    }

    [TestMethod]
    public void SinglePrecisionOverload_RoundsTheDoubleResultOnce()
    {
        var source = new PremultipliedColorF(0.75f, 0.375f, 0f, 0.75f);
        var backdrop = new PremultipliedColorF(0f, 0.125f, 0.25f, 0.25f);

        PremultipliedColorF actual = Compositor.Composite(source, backdrop, BlendMode.Normal, CompositeOperator.SourceOver);

        Assert.AreEqual(new PremultipliedColorF(0.75f, 0.40625f, 0.0625f, 0.8125f), actual);
    }

    // ------------------------------------------------------------------ argument checks

    [TestMethod]
    public void Composite_WithAnUndefinedModeOrOperator_Throws()
    {
        ArgumentOutOfRangeException blend = Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(s_source, s_backdrop, (BlendMode)16, CompositeOperator.SourceOver));
        ArgumentOutOfRangeException op = Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(s_source, s_backdrop, BlendMode.Normal, (CompositeOperator)13));
        ArgumentOutOfRangeException factors = Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Factors((CompositeOperator)(-1), 0.5, 0.5));

        Assert.AreEqual("blend", blend.ParamName);
        Assert.AreEqual("composite", op.ParamName);
        Assert.AreEqual("composite", factors.ParamName);
    }

    [TestMethod]
    public void Composite_WithANonFiniteColorOrAnAlphaOutsideZeroToOne_Throws()
    {
        var nan = new PremultipliedColorD(double.NaN, 0.0, 0.0, 0.5);
        var tooOpaque = new PremultipliedColorD(0.0, 0.0, 0.0, 1.5);
        var negative = new PremultipliedColorD(0.0, 0.0, 0.0, -0.5);

        Assert.AreEqual("source", Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(nan, s_backdrop, BlendMode.Normal, CompositeOperator.SourceOver)).ParamName);
        Assert.AreEqual("backdrop", Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(s_source, tooOpaque, BlendMode.Normal, CompositeOperator.SourceOver)).ParamName);
        Assert.AreEqual("source", Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(negative, s_backdrop, BlendMode.Normal, CompositeOperator.SourceOver)).ParamName);
    }

    [TestMethod]
    public void Composite_WithAnOpacityOutsideZeroToOne_Throws()
    {
        Assert.AreEqual("opacity", Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(s_source, s_backdrop, 1.5, BlendMode.Normal, CompositeOperator.SourceOver)).ParamName);
        Assert.AreEqual("opacity", Assert.Throws<ArgumentOutOfRangeException>(() => Compositor.Composite(s_source, s_backdrop, double.NaN, BlendMode.Normal, CompositeOperator.SourceOver)).ParamName);
    }
}
