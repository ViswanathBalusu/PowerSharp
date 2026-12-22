// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The names and the numbers of the presets (T20.10.08).</summary>
[TestClass]
[Requirement("FR-ANI-170")]
[Requirement("FR-ANI-171")]
[Requirement("FR-ANI-172")]
[Requirement("FR-ANI-179")]
[Requirement("FR-ANI-180")]
public sealed class EffectPresetsTests
{
    [TestMethod]
    public void TheEnumerations_HaveTheNamesOfTheInventory()
    {
        Assert.HasCount(157, Enum.GetNames<EffectType>());
        Assert.HasCount(52, Enum.GetNames<EffectSubtype>());
        Assert.AreEqual(EffectType.Ascend, Enum.Parse<EffectType>("FloatUp"));
        Assert.AreEqual(EffectType.Descend, Enum.Parse<EffectType>("FloatDown"));
    }

    [TestMethod]
    public void EveryName_StandsForAPreset()
    {
        foreach (EffectType type in Enum.GetValues<EffectType>())
        {
            EffectPresetKey key = EffectPresets.Resolve(type);
            Assert.IsNotNull(EffectPresets.Find(key.Class, key.PresetId), type.ToString());
        }

        Assert.AreEqual(EffectPresets.All.Count, EffectPresets.All.Select(static preset => (preset.Key.Class, preset.Key.PresetId)).Distinct().Count());
        Assert.IsTrue(EffectPresets.All.All(static preset => preset.FindSubtype(preset.Key.Subtype) is not null));
        Assert.IsGreaterThan(0, EffectPresets.CatalogVersion);
    }

    // The numbers are those that PowerPoint wrote into the decks of the catalog.
    [TestMethod]
    [DataRow(EffectType.Appear, EffectSubtype.None, null, EffectClass.Entrance, 1, 0)]
    [DataRow(EffectType.Fly, EffectSubtype.None, null, EffectClass.Entrance, 2, 4)]
    [DataRow(EffectType.Fly, EffectSubtype.BottomLeft, EffectClass.Exit, EffectClass.Exit, 2, 12)]
    [DataRow(EffectType.Fade, EffectSubtype.None, EffectClass.Exit, EffectClass.Exit, 10, 0)]
    [DataRow(EffectType.Wheel, EffectSubtype.Wheel8, null, EffectClass.Entrance, 21, 8)]
    [DataRow(EffectType.Spin, EffectSubtype.None, null, EffectClass.Emphasis, 8, 0)]
    [DataRow(EffectType.PathRight, EffectSubtype.None, null, EffectClass.MotionPath, 63, 0)]
    public void AName_GivesTheNumbers(EffectType type, EffectSubtype subtype, EffectClass? effectClass, EffectClass expectedClass, int id, int subtypeId)
    {
        Assert.AreEqual(new EffectPresetKey(expectedClass, id, subtypeId), EffectPresets.Resolve(type, subtype, effectClass));
    }

    [TestMethod]
    public void APairThatDoesNotExist_IsRefusedWithWhatDoes()
    {
        string message = Assert.ThrowsExactly<ArgumentException>(() => EffectPresets.Resolve(EffectType.Wipe, EffectSubtype.TopLeft)).Message;
        StringAssert.Contains(message, "Its options are: Top, Right, Bottom, Left.");
        message = Assert.ThrowsExactly<ArgumentException>(() => EffectPresets.Resolve(EffectType.Spin, effectClass: EffectClass.Exit)).Message;
        StringAssert.Contains(message, "These classes have it: Emphasis.");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EffectPresets.Resolve((EffectType)999));
    }

    [TestMethod]
    public void ANameOrAnAlias_IsFoundWithoutRegardToCase()
    {
        Assert.AreEqual(new EffectPresetKey(EffectClass.Entrance, 10), EffectPresets.FindByName("FADE")!.Key, "The entrance comes first.");
        Assert.AreEqual(new EffectPresetKey(EffectClass.Exit, 10), EffectPresets.FindByName("fade", EffectClass.Exit)!.Key);
        Assert.AreEqual(EffectPresets.FindByName("fly"), EffectPresets.FindByName("flyIn"));
        Assert.AreEqual(EffectPresets.Find(EffectClass.Exit, 2), EffectPresets.FindByName("flyOut"));
        Assert.AreEqual(EffectPresets.Find(EffectClass.Emphasis, 26), EffectPresets.FindByName("pulse"));
        Assert.IsNull(EffectPresets.FindByName("spin", EffectClass.Entrance));
        Assert.IsNull(EffectPresets.FindByName("no effect"));
        Assert.IsNull(EffectPresets.Find(EffectClass.Entrance, 9999));
    }

    [TestMethod]
    public void APresetThatTheCatalogDoesNotHave_KeepsItsKey_AndIsReportedOnce()
    {
        string known = TimingFixtures.Level(3, "indefinite", TimingFixtures.Level(4, "0", TimingFixtures.Effect(5) + Unknown(10, "777") + Unknown(20, "777") + Unknown(30, "778")));
        (SlideTiming timing, string codes) = TimingFixtures.Read(TimingFixtures.MainSequence(known));
        IReadOnlyList<AnimationEffect> effects = timing.MainSequence.Effects;

        Assert.AreEqual("PS2004 PS2004", codes);
        Assert.AreEqual(new EffectPresetKey(EffectClass.Entrance, 777, 3), effects[1].Preset);
        Assert.IsNull(effects[1].PresetInfo);
        Assert.IsFalse(effects[1].MatchesTemplate);
        Assert.IsNotNull(effects[0].PresetInfo);

        static string Unknown(int id, string preset)
        {
            return TimingFixtures.Effect(id, "withEffect").Replace("presetID=\"1\" presetClass=\"entr\" presetSubtype=\"0\"", "presetID=\"" + preset + "\" presetClass=\"entr\" presetSubtype=\"3\"", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void AChangeOfABehavior_IsSeen_AndAChangeOfTheEffectIsNot()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fly), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(3) });
        Assert.IsTrue(effect.MatchesTemplate);
        effect.Timing.Repeat = EffectRepeat.Count(3);
        effect.Timing.Duration = TimeSpan.FromSeconds(1);
        effect.Timing.Delay = TimeSpan.FromSeconds(1);
        Assert.IsTrue(effect.MatchesTemplate);

        effect.Behaviors.OfType<AnimateBehavior>().First().AttributeNames.Clear();
        Assert.IsFalse(effect.MatchesTemplate);
        Assert.AreEqual(new EffectPresetKey(EffectClass.Entrance, 2, 4), effect.Preset, "The effect keeps its name.");
    }
}
