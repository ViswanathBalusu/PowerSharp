// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="AnimateBehavior"/>, <see cref="KeyframeList"/>, <see cref="AnimationKeyframe"/> and <see cref="AnimVariant"/>
/// (T20.05.02, chapter 20 section 3.5, FR-ANI-062, FR-ANI-063, FR-ANI-064, SR-ANI-062 to SR-ANI-064).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-062")]
[Requirement("FR-ANI-063")]
[Requirement("FR-ANI-064")]
public sealed class AnimateBehaviorTests
{
    private static AnimationKeyframe At(int units)
    {
        return new AnimationKeyframe(KeyTime.FromRatio(new Ratio(units)), new FloatVariant(units));
    }

    private static AnimationKeyframe Indefinite()
    {
        return new AnimationKeyframe(KeyTime.Indefinite);
    }

    // The times in units of 1/100,000, with -1 for an indefinite time.
    private static void AssertUnits(KeyframeList list, params ReadOnlySpan<int> expected)
    {
        int[] actual = [.. list.Select(static keyframe => keyframe.Time.IsIndefinite ? -1 : keyframe.Time.Fraction!.Value.Units)];
        CollectionAssert.AreEqual(expected.ToArray(), actual);
    }

    // ---- The behavior ----

    [TestMethod]
    public void NewBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateBehavior();

        Assert.IsNull(behavior.FromValue);
        Assert.IsNull(behavior.ToValue);
        Assert.IsNull(behavior.ByValue);
        Assert.IsNull(behavior.CalcMode);
        Assert.IsNull(behavior.CalcModeToken);
        Assert.IsNull(behavior.ValueType);
        Assert.IsNull(behavior.ValueTypeToken);
        Assert.AreEqual(0, behavior.Keyframes.Count);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    public void Values_AreRawTextKeptVerbatim_AndSeparateFromTheCommonBehaviorData()
    {
        var behavior = new AnimateBehavior
        {
            FromValue = "#ppt_x",
            ToValue = " 0.5 ",
            ByValue = string.Empty,
            From = "common-from",
            To = "common-to",
            By = "common-by",
        };

        Assert.AreEqual("#ppt_x", behavior.FromValue);
        Assert.AreEqual(" 0.5 ", behavior.ToValue);
        Assert.AreEqual(string.Empty, behavior.ByValue, "An empty value is declared, not absent.");
        Assert.AreEqual("common-from", behavior.From);
        Assert.AreEqual("common-to", behavior.To);
        Assert.AreEqual("common-by", behavior.By);

        behavior.FromValue = null;
        behavior.ByValue = null;

        Assert.IsNull(behavior.FromValue);
        Assert.IsNull(behavior.ByValue);
        Assert.AreEqual("common-from", behavior.From);
    }

    [TestMethod]
    [DataRow(AnimateCalcMode.Discrete, "discrete")]
    [DataRow(AnimateCalcMode.Linear, "lin")]
    [DataRow(AnimateCalcMode.Formula, "fmla")]
    public void CalcMode_MapsToItsToken(AnimateCalcMode value, string token)
    {
        var behavior = new AnimateBehavior { CalcMode = value };

        Assert.AreEqual(value, behavior.CalcMode);
        Assert.AreEqual(token, behavior.CalcModeToken);

        var fromFile = new AnimateBehavior();
        fromFile.SetCalcModeFromToken(token);

        Assert.AreEqual(value, fromFile.CalcMode);
        Assert.AreEqual(token, fromFile.CalcModeToken);
    }

    [TestMethod]
    [DataRow(AnimateValueType.String, "str")]
    [DataRow(AnimateValueType.Number, "num")]
    [DataRow(AnimateValueType.Color, "clr")]
    public void ValueType_MapsToItsToken(AnimateValueType value, string token)
    {
        var behavior = new AnimateBehavior { ValueType = value };

        Assert.AreEqual(value, behavior.ValueType);
        Assert.AreEqual(token, behavior.ValueTypeToken);

        var fromFile = new AnimateBehavior();
        fromFile.SetValueTypeFromToken(token);

        Assert.AreEqual(value, fromFile.ValueType);
        Assert.AreEqual(token, fromFile.ValueTypeToken);
    }

    [TestMethod]
    public void TokensThatTheSchemaDoesNotDefine_AreKeptAsUnknown_AndUnknownCannotBeAssigned()
    {
        var behavior = new AnimateBehavior();

        behavior.SetCalcModeFromToken("Lin");
        behavior.SetValueTypeFromToken("number");

        Assert.AreEqual(AnimateCalcMode.Unknown, behavior.CalcMode);
        Assert.AreEqual("Lin", behavior.CalcModeToken, "Tokens are case-sensitive.");
        Assert.AreEqual(AnimateValueType.Unknown, behavior.ValueType);
        Assert.AreEqual("number", behavior.ValueTypeToken);

        behavior.CalcMode = AnimateCalcMode.Unknown;
        Assert.AreEqual("Lin", behavior.CalcModeToken, "Assigning the unknown value again keeps its token.");

        behavior.CalcMode = AnimateCalcMode.Linear;
        Assert.AreEqual("lin", behavior.CalcModeToken);
        Assert.ThrowsExactly<ArgumentException>(() => behavior.CalcMode = AnimateCalcMode.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => new AnimateBehavior().ValueType = AnimateValueType.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.CalcMode = (AnimateCalcMode)42);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.ValueType = (AnimateValueType)(-1));
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetCalcModeFromToken(null!));
    }

    [TestMethod]
    public void Enumerations_CanBeCleared()
    {
        var behavior = new AnimateBehavior { CalcMode = AnimateCalcMode.Discrete, ValueType = AnimateValueType.String };

        behavior.CalcMode = null;
        behavior.ValueType = null;

        Assert.IsNull(behavior.CalcMode);
        Assert.IsNull(behavior.CalcModeToken);
        Assert.IsNull(behavior.ValueType);
        Assert.IsNull(behavior.ValueTypeToken);
    }

    [TestMethod]
    public void Keyframes_AreCreatedOnceAndOwnedByTheBehavior()
    {
        var first = new AnimateBehavior();
        var second = new AnimateBehavior();

        first.Keyframes.Add(At(0));

        KeyframeList list = first.Keyframes;
        Assert.AreSame(list, first.Keyframes);
        Assert.AreNotSame(first.Keyframes, second.Keyframes);
        Assert.AreEqual(1, first.Keyframes.Count);
        Assert.AreEqual(0, second.Keyframes.Count);
        Assert.AreSame(first, first.Keyframes.Parent);
    }

    [TestMethod]
    public void Behavior_CanBeAChildOfAContainer_AndItsChangesAreMutationsOfThePresentation()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var behavior = new AnimateBehavior();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(behavior);

        long version = presentation.Version;
        behavior.FromValue = "0";
        Assert.AreEqual(version + 1, presentation.Version);
        behavior.FromValue = "0";
        Assert.AreEqual(version + 1, presentation.Version, "Assigning the same value changes nothing.");
        behavior.CalcMode = AnimateCalcMode.Linear;
        behavior.ValueType = AnimateValueType.Number;
        Assert.AreEqual(version + 3, presentation.Version);
        behavior.Keyframes.Add(At(0));
        Assert.AreEqual(version + 4, presentation.Version);
        behavior.Keyframes.Add(At(100_000));
        behavior.Keyframes.Replace(1, At(50_000));
        behavior.Keyframes.RemoveAt(0);
        Assert.AreEqual(version + 7, presentation.Version);
        behavior.Keyframes.Replace(0, At(50_000));
        Assert.IsFalse(behavior.Keyframes.Remove(At(0)));
        behavior.Keyframes.Clear();
        Assert.AreEqual(version + 8, presentation.Version, "No-op replacements and failed removals record nothing; clearing is one mutation.");
        behavior.Keyframes.Clear();
        Assert.AreEqual(version + 8, presentation.Version);
    }

    // ---- The keyframes ----

    [TestMethod]
    public void Keyframe_CarriesATime_AnOptionalValue_AndAnOptionalFormula()
    {
        var full = new AnimationKeyframe(KeyTime.FromFraction(0.5), new StringVariant("visible"), "$*2");
        var bare = new AnimationKeyframe(KeyTime.Start);

        Assert.AreEqual(KeyTime.FromRatio(new Ratio(50_000)), full.Time);
        Assert.AreEqual(new StringVariant("visible"), full.Value);
        Assert.AreEqual("$*2", full.Formula);
        Assert.IsNull(bare.Value);
        Assert.IsNull(bare.Formula);
        Assert.AreEqual(new AnimationKeyframe(KeyTime.Start, null, null), bare);
        Assert.AreNotEqual(bare, bare with { Formula = string.Empty });
    }

    [TestMethod]
    public void KeyframeList_KeepsTheOrderOfInsertion_WhenTheTimesDoNotDecrease()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;

        list.Add(At(0));
        list.Add(At(30_000));
        list.Add(At(30_000));
        list.Add(At(100_000));
        list.Insert(1, At(10_000));

        AssertUnits(list, 0, 10_000, 30_000, 30_000, 100_000);
        Assert.AreEqual(5, list.Count);
        Assert.AreEqual(At(10_000), list[1]);
        Assert.AreEqual(1, list.IndexOf(At(10_000)));
        Assert.IsTrue(list.Contains(At(100_000)));
        Assert.IsFalse(list.Contains(At(99_999)));
    }

    [TestMethod]
    public void KeyframeList_RejectsAnOutOfOrderInsertion_AndStaysAsItWas()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;
        list.Add(At(0));
        list.Add(At(50_000));
        list.Add(At(100_000));

        ArgumentException append = Assert.ThrowsExactly<ArgumentException>(() => list.Add(At(40_000)));
        Assert.AreEqual("keyframe", append.ParamName);
        StringAssert.Contains(append.Message, "40000");
        StringAssert.Contains(append.Message, "100000");
        Assert.ThrowsExactly<ArgumentException>(() => list.Insert(0, At(1)));
        Assert.ThrowsExactly<ArgumentException>(() => list.Insert(1, At(60_000)));
        Assert.ThrowsExactly<ArgumentException>(() => list.Insert(2, At(40_000)));
        Assert.ThrowsExactly<ArgumentException>(() => list.Insert(3, At(99_999)));

        AssertUnits(list, 0, 50_000, 100_000);
    }

    [TestMethod]
    public void KeyframeList_Replace_ChecksTheOrderAgainstTheNeighboursOnly()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;
        list.Add(At(0));
        list.Add(At(50_000));
        list.Add(At(100_000));

        list.Replace(1, At(0));
        list.Replace(1, At(100_000));
        list.Replace(1, At(25_000));
        Assert.ThrowsExactly<ArgumentException>(() => list.Replace(2, At(24_999)));
        Assert.ThrowsExactly<ArgumentException>(() => list.Replace(0, At(25_001)));

        AssertUnits(list, 0, 25_000, 100_000);
    }

    [TestMethod]
    public void KeyframeList_IndefiniteTimes_HoldThePreviousValue_AndFitAnywhere()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;

        list.Add(Indefinite());
        list.Add(At(20_000));
        list.Add(Indefinite());
        list.Add(At(80_000));
        list.Insert(2, At(20_000));
        list.Insert(0, At(0));

        AssertUnits(list, 0, -1, 20_000, 20_000, -1, 80_000);
        Assert.ThrowsExactly<ArgumentException>(() => list.Add(At(79_999)), "The indefinite time does not reset the order.");
        Assert.ThrowsExactly<ArgumentException>(() => list.Insert(1, At(20_001)));
        list.Replace(1, At(10_000));
        list.Replace(3, Indefinite());
        AssertUnits(list, 0, 10_000, 20_000, -1, -1, 80_000);
    }

    [TestMethod]
    public void KeyframeList_Removal_NeverBreaksTheOrder()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;
        list.Add(At(0));
        list.Add(At(40_000));
        list.Add(At(100_000));

        Assert.IsTrue(list.Remove(At(40_000)));
        list.RemoveAt(0);

        AssertUnits(list, 100_000);
        Assert.IsFalse(list.Remove(At(5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.RemoveAt(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.RemoveAt(-1));
    }

    [TestMethod]
    public void KeyframeList_ChecksItsArguments()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;
        list.Add(At(0));

        Assert.ThrowsExactly<ArgumentNullException>(() => list.Add(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => list.Insert(0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => list.Replace(0, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => list.IndexOf(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.Insert(-1, At(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.Insert(2, At(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => list.Replace(1, At(0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = list[1]);
        Assert.AreEqual(1, list.Count);
    }

    [TestMethod]
    public void KeyframeList_ThrowsWhenChangedDuringEnumeration()
    {
        KeyframeList list = new AnimateBehavior().Keyframes;
        list.Add(At(0));
        list.Add(At(1));

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (AnimationKeyframe unused in list)
            {
                list.Add(At(2));
            }
        });
    }

    // ---- The variants ----

    [TestMethod]
    public void Variants_AreExactlyTheFiveChoicesOfTheSchema_WithValueEquality()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        AnimVariant[] variants =
        [
            new BoolVariant(true),
            new IntVariant(-7),
            new FloatVariant(1.5f),
            new StringVariant("hidden"),
            new ColorVariant(red),
        ];

        Assert.IsTrue(((BoolVariant)variants[0]).Value);
        Assert.AreEqual(-7, ((IntVariant)variants[1]).Value);
        Assert.AreEqual(1.5f, ((FloatVariant)variants[2]).Value);
        Assert.AreEqual("hidden", ((StringVariant)variants[3]).Value);
        Assert.AreSame(red, ((ColorVariant)variants[4]).Value);

        Assert.AreEqual(new BoolVariant(true), variants[0]);
        Assert.AreEqual(new IntVariant(-7), variants[1]);
        Assert.AreEqual(new FloatVariant(1.5f), variants[2]);
        Assert.AreEqual(new StringVariant("hidden"), variants[3]);
        Assert.AreEqual(new ColorVariant(ColorSpec.FromSrgb(255, 0, 0)), variants[4]);
        Assert.AreEqual(new StringVariant("hidden").GetHashCode(), variants[3].GetHashCode());

        for (int i = 0; i < variants.Length; i++)
        {
            for (int j = 0; j < variants.Length; j++)
            {
                Assert.AreEqual(i == j, variants[i].Equals(variants[j]), $"{variants[i]} against {variants[j]}");
            }
        }

        Assert.AreNotEqual<AnimVariant>(new IntVariant(1), new FloatVariant(1));
        Assert.AreNotEqual<AnimVariant>(new BoolVariant(false), new IntVariant(0));
        Assert.AreNotEqual(new ColorVariant(red), new ColorVariant(ColorSpec.FromSrgb(255, 0, 1)));
        Assert.IsEmpty(typeof(AnimVariant).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public));
    }

    [TestMethod]
    public void Variants_KeepTheirValueAsGiven()
    {
        Assert.AreEqual(string.Empty, new StringVariant(string.Empty).Value, "The empty string is a string value.");
        Assert.AreEqual(" #ppt_x * 2 ", new StringVariant(" #ppt_x * 2 ").Value, "Numeric strings are formulas that stay as written.");
        Assert.AreEqual(int.MinValue, new IntVariant(int.MinValue).Value);
        Assert.IsTrue(float.IsNaN(new FloatVariant(float.NaN).Value));
        Assert.AreEqual(new FloatVariant(float.NaN), new FloatVariant(float.NaN), "A value of the schema type float is kept, and equal to itself.");
        Assert.AreEqual(float.PositiveInfinity, new FloatVariant(float.PositiveInfinity).Value);
        Assert.AreEqual(0.1f, new FloatVariant(0.1f).Value);
    }

    [TestMethod]
    public void Variants_RejectNullValues()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new StringVariant(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ColorVariant(null!));
    }

    [TestMethod]
    public void KeyframesCanHoldEveryVariantKind()
    {
        var behavior = new AnimateBehavior { CalcMode = AnimateCalcMode.Discrete, ValueType = AnimateValueType.String };
        AnimVariant[] values = [new BoolVariant(false), new IntVariant(3), new FloatVariant(0.25f), new StringVariant("visible"), new ColorVariant(ColorSpec.FromHex("336699"))];

        for (int i = 0; i < values.Length; i++)
        {
            behavior.Keyframes.Add(new AnimationKeyframe(KeyTime.FromRatio(new Ratio(i * 25_000)), values[i]));
        }

        for (int i = 0; i < values.Length; i++)
        {
            Assert.AreEqual(values[i], behavior.Keyframes[i].Value);
        }
    }
}
