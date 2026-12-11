// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="AnimateColorBehavior"/>, <see cref="ColorOffset"/>, <see cref="AnimateRotationBehavior"/>,
/// <see cref="AnimateScaleBehavior"/>, <see cref="ScalePoint"/> and <see cref="SetBehavior"/> (T20.05.03, chapter 20 section 3.5,
/// FR-ANI-065, FR-ANI-069, FR-ANI-070, FR-ANI-071, SR-ANI-064, SR-ANI-065, SR-ANI-068, SR-ANI-069).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-065")]
[Requirement("FR-ANI-069")]
[Requirement("FR-ANI-070")]
[Requirement("FR-ANI-071")]
public sealed class ColorRotationScaleSetTests
{
    // ---- The color behavior ----

    [TestMethod]
    public void NewColorBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateColorBehavior();

        Assert.IsNull(behavior.ColorSpace);
        Assert.IsNull(behavior.ColorSpaceToken);
        Assert.IsNull(behavior.Direction);
        Assert.IsNull(behavior.DirectionToken);
        Assert.IsNull(behavior.FromColor);
        Assert.IsNull(behavior.ToColor);
        Assert.IsNull(behavior.ByOffset);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    [DataRow(ColorAnimationSpace.Rgb, "rgb")]
    [DataRow(ColorAnimationSpace.Hsl, "hsl")]
    public void ColorSpace_MapsToItsToken(ColorAnimationSpace value, string token)
    {
        var behavior = new AnimateColorBehavior { ColorSpace = value };

        Assert.AreEqual(value, behavior.ColorSpace);
        Assert.AreEqual(token, behavior.ColorSpaceToken);

        var fromFile = new AnimateColorBehavior();
        fromFile.SetColorSpaceFromToken(token);

        Assert.AreEqual(value, fromFile.ColorSpace);
        Assert.AreEqual(token, fromFile.ColorSpaceToken);
    }

    [TestMethod]
    [DataRow(ColorAnimationDirection.Clockwise, "cw")]
    [DataRow(ColorAnimationDirection.CounterClockwise, "ccw")]
    public void Direction_MapsToItsToken(ColorAnimationDirection value, string token)
    {
        var behavior = new AnimateColorBehavior { Direction = value };

        Assert.AreEqual(value, behavior.Direction);
        Assert.AreEqual(token, behavior.DirectionToken);

        var fromFile = new AnimateColorBehavior();
        fromFile.SetDirectionFromToken(token);

        Assert.AreEqual(value, fromFile.Direction);
        Assert.AreEqual(token, fromFile.DirectionToken);
    }

    [TestMethod]
    public void ColorEnumerations_KeepUnknownTokens_AndRejectBadValues()
    {
        var behavior = new AnimateColorBehavior();

        behavior.SetColorSpaceFromToken("RGB");
        behavior.SetDirectionFromToken("clockwise");

        Assert.AreEqual(ColorAnimationSpace.Unknown, behavior.ColorSpace);
        Assert.AreEqual("RGB", behavior.ColorSpaceToken);
        Assert.AreEqual(ColorAnimationDirection.Unknown, behavior.Direction);
        Assert.AreEqual("clockwise", behavior.DirectionToken);

        behavior.ColorSpace = ColorAnimationSpace.Unknown;
        behavior.Direction = ColorAnimationDirection.Unknown;
        Assert.AreEqual("RGB", behavior.ColorSpaceToken, "Assigning the unknown value it already has changes nothing.");
        Assert.AreEqual("clockwise", behavior.DirectionToken);

        behavior.ColorSpace = ColorAnimationSpace.Hsl;
        behavior.Direction = ColorAnimationDirection.Clockwise;

        Assert.ThrowsExactly<ArgumentException>(() => behavior.ColorSpace = ColorAnimationSpace.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => behavior.Direction = ColorAnimationDirection.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.ColorSpace = (ColorAnimationSpace)7);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Direction = (ColorAnimationDirection)(-1));
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetColorSpaceFromToken(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetDirectionFromToken(null!));

        behavior.ColorSpace = null;
        behavior.Direction = null;

        Assert.IsNull(behavior.ColorSpaceToken);
        Assert.IsNull(behavior.DirectionToken);
    }

    [TestMethod]
    public void Colors_AreKeptUnresolved_AsTheFileDeclaresThem()
    {
        var from = ColorSpec.FromScheme(SchemeColor.Accent1);
        var to = ColorSpec.FromSrgb(255, 0, 0);
        var behavior = new AnimateColorBehavior { FromColor = from, ToColor = to };

        Assert.AreSame(from, behavior.FromColor);
        Assert.AreSame(to, behavior.ToColor);

        behavior.FromColor = null;
        behavior.ToColor = null;

        Assert.IsNull(behavior.FromColor);
        Assert.IsNull(behavior.ToColor);
    }

    [TestMethod]
    public void RgbOffset_HoldsPerChannelRatios_IncludingNegativeOnes()
    {
        var offset = new RgbOffset(new Ratio(25_000), Ratio.Zero, new Ratio(-100_000));
        var behavior = new AnimateColorBehavior { ColorSpace = ColorAnimationSpace.Rgb, ByOffset = offset };

        Assert.AreSame(offset, behavior.ByOffset);
        Assert.AreEqual(new Ratio(25_000), offset.Red);
        Assert.AreEqual(Ratio.Zero, offset.Green);
        Assert.AreEqual(new Ratio(-100_000), offset.Blue);
        Assert.IsInstanceOfType<ColorOffset>(offset);
        Assert.AreEqual(new RgbOffset(new Ratio(25_000), Ratio.Zero, new Ratio(-100_000)), offset);
        Assert.AreNotEqual(new RgbOffset(new Ratio(25_000), Ratio.Zero, new Ratio(-99_999)), offset);
    }

    [TestMethod]
    public void HslOffset_HoldsAHueAngleWithoutRangeLimits_AndRatios()
    {
        var offset = new HslOffset(Angle.FromDegrees(-30), new Ratio(10_000), new Ratio(-5_000));
        var turns = new HslOffset(Angle.FromDegrees(720 + 15), Ratio.Zero, Ratio.Zero);
        var behavior = new AnimateColorBehavior { ColorSpace = ColorAnimationSpace.Hsl, Direction = ColorAnimationDirection.CounterClockwise, ByOffset = offset };

        Assert.AreSame(offset, behavior.ByOffset);
        Assert.AreEqual(-1_800_000, offset.Hue.Units);
        Assert.AreEqual(new Ratio(10_000), offset.Saturation);
        Assert.AreEqual(new Ratio(-5_000), offset.Luminance);
        Assert.AreEqual(735.0, turns.Hue.Degrees, "Multiple turns are kept.");

        behavior.ByOffset = turns;
        Assert.AreSame(turns, behavior.ByOffset);

        behavior.ByOffset = null;
        Assert.IsNull(behavior.ByOffset);
    }

    [TestMethod]
    public void ColorOffsets_AreValues_AndTheTwoKindsDiffer()
    {
        ColorOffset rgb = new RgbOffset(Ratio.Zero, Ratio.Zero, Ratio.Zero);
        ColorOffset hsl = new HslOffset(Angle.Zero, Ratio.Zero, Ratio.Zero);

        Assert.AreNotEqual(rgb, hsl);
        Assert.AreEqual(new HslOffset(Angle.Zero, Ratio.Zero, Ratio.Zero), hsl);
        Assert.AreEqual(new HslOffset(Angle.Zero, Ratio.Zero, Ratio.Zero).GetHashCode(), hsl.GetHashCode());
        Assert.AreNotEqual(new HslOffset(Angle.Zero, Ratio.Zero, Ratio.Zero), new HslOffset(new Angle(21_600_000), Ratio.Zero, Ratio.Zero), "A full turn is not zero: nothing is normalized.");
    }

    [TestMethod]
    public void ColorBehavior_CarriesTheCommonBehaviorData_WithoutHidingIt()
    {
        var behavior = new AnimateColorBehavior { From = "raw-from", To = "raw-to", By = "raw-by", Override = BehaviorOverride.ChildStyle };

        Assert.AreEqual("raw-from", behavior.From);
        Assert.AreEqual("raw-to", behavior.To);
        Assert.AreEqual("raw-by", behavior.By);
        Assert.AreEqual(BehaviorOverride.ChildStyle, behavior.Override);
        Assert.IsNull(behavior.FromColor);
        Assert.IsNull(behavior.ByOffset);
    }

    [TestMethod]
    public void ColorBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        AnimateColorBehavior behavior = AttachToTimeline(presentation, new AnimateColorBehavior());
        var blue = ColorSpec.FromSrgb(0, 0, 255);
        var offset = new HslOffset(Angle.Quarter, Ratio.Zero, Ratio.Zero);

        long version = presentation.Version;
        behavior.ColorSpace = ColorAnimationSpace.Hsl;
        behavior.Direction = ColorAnimationDirection.Clockwise;
        behavior.FromColor = ColorSpec.FromSrgb(255, 0, 0);
        behavior.ToColor = blue;
        behavior.ByOffset = offset;
        Assert.AreEqual(version + 5, presentation.Version);

        behavior.ColorSpace = ColorAnimationSpace.Hsl;
        behavior.Direction = ColorAnimationDirection.Clockwise;
        behavior.FromColor = ColorSpec.FromSrgb(255, 0, 0);
        behavior.ToColor = ColorSpec.FromSrgb(0, 0, 255);
        behavior.ByOffset = new HslOffset(Angle.Quarter, Ratio.Zero, Ratio.Zero);
        Assert.AreEqual(version + 5, presentation.Version, "Assigning an equal value changes nothing.");

        behavior.ByOffset = new RgbOffset(Ratio.Zero, Ratio.Zero, Ratio.Zero);
        Assert.AreEqual(version + 6, presentation.Version);
    }

    // ---- The rotation behavior ----

    [TestMethod]
    public void NewRotationBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateRotationBehavior();

        Assert.IsNull(behavior.By);
        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    public void Rotation_HoldsAnglesInSixtyThousandthsOfADegree_WithoutRangeLimits()
    {
        var behavior = new AnimateRotationBehavior
        {
            From = Angle.Zero,
            To = new Angle(2 * Angle.FullCircleUnits + 5_400_000),
            By = Angle.FromDegrees(-45),
        };

        Assert.AreEqual(Angle.Zero, behavior.From, "A declared zero angle is not an absent angle.");
        Assert.AreEqual(450.0 + 360.0, behavior.To!.Value.Degrees);
        Assert.AreEqual(48_600_000, behavior.To.Value.Units, "Two turns and a quarter are not normalized.");
        Assert.AreEqual(-2_700_000, behavior.By!.Value.Units);

        behavior.By = new Angle(int.MinValue);
        Assert.AreEqual(int.MinValue, behavior.By.Value.Units);

        behavior.From = null;
        behavior.To = null;
        behavior.By = null;

        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);
        Assert.IsNull(behavior.By);
    }

    [TestMethod]
    public void Rotation_AnglesAreSeparateFromTheRawCommonBehaviorValues()
    {
        var behavior = new AnimateRotationBehavior { By = Angle.Quarter, From = Angle.Half, To = Angle.Zero };
        BehaviorNode asBase = behavior;

        Assert.IsNull(asBase.By, "The typed angle is p:animRot@by, not p:cBhvr@by.");
        Assert.IsNull(asBase.From);
        Assert.IsNull(asBase.To);

        asBase.By = "raw-by";
        asBase.From = "raw-from";
        asBase.To = "raw-to";

        Assert.AreEqual("raw-by", asBase.By);
        Assert.AreEqual(Angle.Quarter, behavior.By, "Setting the raw text leaves the typed angle as it was.");
        Assert.AreEqual(Angle.Half, behavior.From);
        Assert.AreEqual(Angle.Zero, behavior.To);

        behavior.By = null;

        Assert.AreEqual("raw-by", asBase.By, "Clearing the typed angle leaves the raw text as it was.");
    }

    [TestMethod]
    public void RotationBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        AnimateRotationBehavior behavior = AttachToTimeline(presentation, new AnimateRotationBehavior());

        long version = presentation.Version;
        behavior.By = Angle.FromDegrees(90);
        behavior.From = Angle.Zero;
        behavior.To = new Angle(Angle.FullCircleUnits);
        Assert.AreEqual(version + 3, presentation.Version);

        behavior.By = new Angle(5_400_000);
        behavior.From = new Angle(0);
        behavior.To = new Angle(21_600_000);
        Assert.AreEqual(version + 3, presentation.Version, "Assigning an equal value changes nothing.");

        behavior.To = Angle.Zero;
        Assert.AreEqual(version + 4, presentation.Version, "A full turn and zero are different values.");
    }

    // ---- The scale behavior ----

    [TestMethod]
    public void NewScaleBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateScaleBehavior();

        Assert.IsNull(behavior.ZoomContents);
        Assert.IsNull(behavior.By);
        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    public void Scale_HoldsRatioPairs_WhereOneHundredThousandIsOneHundredPercent()
    {
        var behavior = new AnimateScaleBehavior
        {
            From = new ScalePoint(Ratio.One, Ratio.One),
            To = new ScalePoint(new Ratio(150_000), new Ratio(50_000)),
            By = new ScalePoint(new Ratio(10_000), Ratio.Zero),
        };

        Assert.AreEqual(100.0, behavior.From!.Value.X.Percent);
        Assert.AreEqual(150_000, behavior.To!.Value.X.Units);
        Assert.AreEqual(50.0, behavior.To.Value.Y.Percent);
        Assert.AreEqual(new ScalePoint(new Ratio(10_000), Ratio.Zero), behavior.By, "A declared factor of zero is not an absent point.");

        behavior.From = null;
        behavior.To = null;
        behavior.By = null;

        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);
        Assert.IsNull(behavior.By);
    }

    [TestMethod]
    public void Scale_AllowsNegativeFactors_ToMirror()
    {
        var behavior = new AnimateScaleBehavior
        {
            To = new ScalePoint(new Ratio(-100_000), Ratio.One),
            By = new ScalePoint(new Ratio(-50_000), new Ratio(-200_000)),
        };

        Assert.AreEqual(new Ratio(-100_000), behavior.To!.Value.X);
        Assert.AreEqual(Ratio.One, behavior.To.Value.Y);
        Assert.AreEqual(-50.0, behavior.By!.Value.X.Percent);
        Assert.AreEqual(new Ratio(-200_000), behavior.By.Value.Y);
    }

    [TestMethod]
    public void ZoomContents_IsDeclaredOrAbsent()
    {
        var behavior = new AnimateScaleBehavior { ZoomContents = false };

        Assert.IsFalse(behavior.ZoomContents);

        behavior.ZoomContents = true;
        Assert.IsTrue(behavior.ZoomContents);

        behavior.ZoomContents = null;
        Assert.IsNull(behavior.ZoomContents);
    }

    [TestMethod]
    public void ScalePoint_IsAValue()
    {
        var point = new ScalePoint(new Ratio(25_000), new Ratio(-75_000));

        Assert.AreEqual(new ScalePoint(new Ratio(25_000), new Ratio(-75_000)), point);
        Assert.AreEqual(new ScalePoint(new Ratio(25_000), new Ratio(-75_000)).GetHashCode(), point.GetHashCode());
        Assert.AreNotEqual(new ScalePoint(new Ratio(-75_000), new Ratio(25_000)), point);
        Assert.AreEqual(new ScalePoint(Ratio.Zero, Ratio.Zero), default);

        (Ratio x, Ratio y) = point;

        Assert.AreEqual(new Ratio(25_000), x);
        Assert.AreEqual(new Ratio(-75_000), y);
    }

    [TestMethod]
    public void Scale_PointsAreSeparateFromTheRawCommonBehaviorValues()
    {
        var behavior = new AnimateScaleBehavior { By = new ScalePoint(Ratio.One, Ratio.One), ZoomContents = true };
        BehaviorNode asBase = behavior;

        Assert.IsNull(asBase.By, "The typed point is p:animScale/p:by, not p:cBhvr@by.");

        asBase.By = "raw-by";
        asBase.From = "raw-from";
        asBase.To = "raw-to";

        Assert.AreEqual("raw-by", asBase.By);
        Assert.AreEqual(new ScalePoint(Ratio.One, Ratio.One), behavior.By, "Setting the raw text leaves the typed point as it was.");
        Assert.IsNull(behavior.From);
        Assert.IsNull(behavior.To);

        behavior.By = null;

        Assert.AreEqual("raw-by", asBase.By, "Clearing the typed point leaves the raw text as it was.");
    }

    [TestMethod]
    public void ScaleBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        AnimateScaleBehavior behavior = AttachToTimeline(presentation, new AnimateScaleBehavior());

        long version = presentation.Version;
        behavior.ZoomContents = true;
        behavior.By = new ScalePoint(new Ratio(1), new Ratio(2));
        behavior.From = new ScalePoint(new Ratio(3), new Ratio(4));
        behavior.To = new ScalePoint(new Ratio(-5), new Ratio(6));
        Assert.AreEqual(version + 4, presentation.Version);

        behavior.ZoomContents = true;
        behavior.By = new ScalePoint(new Ratio(1), new Ratio(2));
        behavior.From = new ScalePoint(new Ratio(3), new Ratio(4));
        behavior.To = new ScalePoint(new Ratio(-5), new Ratio(6));
        Assert.AreEqual(version + 4, presentation.Version, "Assigning an equal value changes nothing.");
    }

    // ---- The set behavior ----

    [TestMethod]
    public void NewSetBehavior_HasNoValue_AndLastsZeroWithoutADuration()
    {
        var behavior = new SetBehavior();

        Assert.IsNull(behavior.ToValue);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Zero, behavior.DefaultDuration, "A set without dur lasts 0 (spec 20 section 6.1).");
    }

    [TestMethod]
    public void SetBehavior_HoldsEachKindOfVariant()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        AnimVariant[] variants =
        [
            new StringVariant("visible"),
            new BoolVariant(true),
            new IntVariant(7),
            new FloatVariant(0.5f),
            new ColorVariant(red),
        ];
        var behavior = new SetBehavior();

        foreach (AnimVariant variant in variants)
        {
            behavior.ToValue = variant;

            Assert.AreSame(variant, behavior.ToValue);
        }

        Assert.AreEqual(new ColorVariant(red), behavior.ToValue);

        behavior.ToValue = null;

        Assert.IsNull(behavior.ToValue);
    }

    [TestMethod]
    public void SetBehavior_KeepsAnExplicitDuration_OverItsDefault()
    {
        var behavior = new SetBehavior { ToValue = new StringVariant("visible") };
        behavior.Timing.Duration = TimeValue.FromMilliseconds(1);

        Assert.AreEqual(TimeValue.FromMilliseconds(1), behavior.Timing.Duration);
        Assert.AreEqual(TimeValue.Zero, behavior.DefaultDuration);
    }

    [TestMethod]
    public void SetBehavior_CarriesTheCommonBehaviorData_WithoutHidingIt()
    {
        var behavior = new SetBehavior { To = "raw-to", ToValue = new IntVariant(1), Additive = BehaviorAdditive.Replace };

        Assert.AreEqual("raw-to", behavior.To);
        Assert.AreEqual(new IntVariant(1), behavior.ToValue);
        Assert.AreEqual(BehaviorAdditive.Replace, behavior.Additive);
    }

    [TestMethod]
    public void SetBehavior_ChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        SetBehavior behavior = AttachToTimeline(presentation, new SetBehavior());

        long version = presentation.Version;
        behavior.ToValue = new StringVariant("visible");
        Assert.AreEqual(version + 1, presentation.Version);

        behavior.ToValue = new StringVariant("visible");
        Assert.AreEqual(version + 1, presentation.Version, "An equal variant changes nothing.");

        behavior.ToValue = new BoolVariant(false);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    private static T AttachToTimeline<T>(Presentation presentation, T behavior)
        where T : BehaviorNode
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.GetOrCreateTiming().Root.Timing.Children.Add(behavior);
        return behavior;
    }
}
