// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>What the mapping tests of the transition families share: each case is read, kept when the slide is written for another reason, and made anew from the model.</summary>
internal static class TransitionMappingCheck
{
    public static IEnumerable<object[]> KindsOf(List<(string Xml, TransitionKind Kind, TransitionOptions Options)> cases, int count)
    {
        TransitionKind[] kinds = [.. cases.Select(static c => c.Kind).Distinct()];
        Assert.HasCount(count, kinds);
        return kinds.Select(static kind => new object[] { kind });
    }

    public static void Verify(IEnumerable<(string Xml, TransitionKind Kind, TransitionOptions Options)> cases, Func<string, string> wrap)
    {
        foreach ((string xml, TransitionKind kind, TransitionOptions options) in cases)
        {
            string markup = wrap(xml);
            var codes = new List<string>();
            using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(markup), codes);
            SlideTransition transition = presentation.Slides[0].Transition!;
            Assert.AreEqual(kind, transition.Kind, xml);
            Assert.AreEqual(options, transition.Options, xml);
            Assert.IsFalse(codes.Any(static code => code.StartsWith("PS20", StringComparison.Ordinal)), xml + ": " + string.Join(' ', codes));

            // Another change on the slide: the transition is written as it was read.
            presentation.Slides[0].Name = "Renamed";
            Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1), xml);

            // The same values set on a slide without a transition give the same markup.
            using Presentation other = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
            SlideTransition created = other.Slides[0].GetOrCreateTransition();
            created.Set(kind, options);
            created.Speed = transition.Speed;
            created.Duration = transition.Duration;
            Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(other), RepairDeck.Slide1), xml);

            // And the change of an option away and back leaves the file alone.
            transition.Set(TransitionKind.Random);
            transition.Set(kind, options);
            Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1), xml);
        }
    }
}

/// <summary>The transitions of ECMA-376 (T20.02.02, SR-ANI-140 to SR-ANI-148).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ANI-140")]
[Requirement("SR-ANI-141")]
[Requirement("SR-ANI-142")]
[Requirement("SR-ANI-143")]
[Requirement("SR-ANI-144")]
[Requirement("SR-ANI-145")]
[Requirement("SR-ANI-146")]
[Requirement("SR-ANI-147")]
[Requirement("SR-ANI-148")]
public sealed class EcmaTransitionMappingTests
{
    public static IEnumerable<object[]> Kinds => TransitionMappingCheck.KindsOf(TransitionCases.Ecma(), 21);

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EveryKindAndOption_MapsBothWays(TransitionKind kind)
    {
        TransitionMappingCheck.Verify(TransitionCases.Ecma().Where(c => c.Kind == kind), static xml => "<p:transition>" + xml + "</p:transition>");
    }

    [TestMethod]
    [DataRow("spd=\"slow\"", TransitionSpeed.Slow)]
    [DataRow("spd=\"med\"", TransitionSpeed.Medium)]
    [DataRow("spd=\"fast\"", TransitionSpeed.Fast)]
    public void Speed_MapsBothWays(string attribute, TransitionSpeed speed)
    {
        TransitionMappingCheck.Verify([("<p:push/>", TransitionKind.Push, new SideDirectionOptions(SideDirection.Left))], xml => "<p:transition " + attribute + ">" + xml + "</p:transition>");
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition " + attribute + "/>"));
        Assert.AreEqual(speed, presentation.Slides[0].Transition!.Speed);
    }

    [TestMethod]
    public void AdvanceSettings_MapBothWays_AlsoWithoutAnEffect()
    {
        const string Markup = "<p:transition advClick=\"0\" advTm=\"7500\"/>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Markup));
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(TransitionKind.None, transition.Kind);
        Assert.IsFalse(transition.AdvanceOnClick);
        Assert.AreEqual(TimeSpan.FromSeconds(7.5), transition.AdvanceAfter);
        Assert.IsNull(transition.Speed);

        transition.AdvanceAfter = TimeSpan.FromSeconds(2);
        Assert.AreEqual("<p:transition advClick=\"0\" advTm=\"2000\"/>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void NoneWithoutAttributes_IsNotWritten()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition spd=\"slow\"><p:fade/></p:transition>"));
        SlideTransition transition = presentation.Slides[0].Transition!;
        transition.Set(TransitionKind.None);
        transition.Speed = null;
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.AreEqual(string.Empty, AnimationDeck.Tail(saved, RepairDeck.Slide1));
        using Presentation again = AnimationDeck.Load(saved);
        Assert.IsNull(again.Slides[0].Transition);
    }

    [TestMethod]
    public void LayoutAndMaster_KeepThePlaceOfTheSchema()
    {
        const string Fade = "<p:transition><p:fade/></p:transition>";
        const string Styles = "<p:hf dt=\"0\"/>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty, layout1: Fade + Styles, master1: Fade + Styles));
        SlideLayout layout = presentation.Slides[0].Layout!;
        Assert.AreEqual(TransitionKind.Fade, layout.Transition!.Kind);
        layout.Transition.Set(TransitionKind.Push);
        layout.Master!.Transition!.Set(TransitionKind.Cut);
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.AreEqual("<p:transition><p:push/></p:transition>" + Styles, AnimationDeck.Tail(saved, RepairDeck.Layout1));
        StringAssert.Contains(AnimationDeck.Tail(saved, RepairDeck.Master1), "</p:sldLayoutIdLst><p:transition><p:cut/></p:transition>" + Styles, StringComparison.Ordinal);
    }

    [TestMethod]
    public void InvalidValues_AreReported_AndStayUntilTheyAreReplaced()
    {
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition spd=\"quick\" advTm=\"-4\"><p:push dir=\"x\"/></p:transition>"), codes);
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(new SideDirectionOptions(SideDirection.Left), transition.Options);
        Assert.IsNull(transition.Speed);
        Assert.IsNull(transition.AdvanceAfter);
        CollectionAssert.Contains(codes, "PS2003");
        transition.AdvanceOnClick = false;
        Assert.AreEqual("<p:transition spd=\"quick\" advClick=\"0\" advTm=\"-4\"><p:push dir=\"x\"/></p:transition>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void WhatTheModelDoesNotKnow_StaysThroughAChange()
    {
        const string Extension = "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:note xmlns:x=\"urn:test:x\" a=\"1\"/></p:ext></p:extLst>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition><p:fade/>" + Extension + "</p:transition>"));
        presentation.Slides[0].Transition!.Speed = TransitionSpeed.Medium;
        Assert.AreEqual("<p:transition spd=\"med\"><p:fade/>" + Extension + "</p:transition>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }
}

/// <summary>The transitions of PowerPoint 2010 (T20.02.03, SR-ANI-160 to SR-ANI-166).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ANI-160")]
[Requirement("SR-ANI-161")]
[Requirement("SR-ANI-162")]
[Requirement("SR-ANI-163")]
[Requirement("SR-ANI-164")]
[Requirement("SR-ANI-165")]
[Requirement("SR-ANI-166")]
public sealed class P14TransitionMappingTests
{
    public static IEnumerable<object[]> Kinds => TransitionMappingCheck.KindsOf(TransitionCases.PowerPoint2010(), 22);

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EveryKindAndOption_MapsBothWays(TransitionKind kind)
    {
        TransitionMappingCheck.Verify(TransitionCases.PowerPoint2010().Where(c => c.Kind == kind), static xml => AnimationDeck.Alternate("p14", " spd=\"slow\" p14:dur=\"2000\"", xml, " spd=\"slow\"", "<p:fade/>"));
    }

    [TestMethod]
    public void Duration_OfAnEcmaKind_KeepsTheKindInTheFallback()
    {
        TransitionMappingCheck.Verify(
            [("<p:push dir=\"u\"/>", TransitionKind.Push, new SideDirectionOptions(SideDirection.Up))],
            static xml => AnimationDeck.Alternate("p14", " spd=\"slow\" p14:dur=\"3250\"", xml, " spd=\"slow\"", xml));
    }
}

/// <summary>The presets of PowerPoint 2013 and Morph (T20.02.04, SR-ANI-180, SR-ANI-181, FR-ANI-311).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ANI-180")]
[Requirement("SR-ANI-181")]
[Requirement("FR-ANI-311")]
public sealed class P15MorphTransitionMappingTests
{
    public static IEnumerable<object[]> Kinds => TransitionMappingCheck.KindsOf(TransitionCases.PowerPoint2012(), 12);

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void EveryPreset_MapsBothWays(TransitionKind kind)
    {
        TransitionMappingCheck.Verify(TransitionCases.PowerPoint2012().Where(c => c.Kind == kind), static xml => AnimationDeck.Alternate("p15 p14", " spd=\"slow\" p14:dur=\"1250\"", xml, " spd=\"slow\"", "<p:fade/>"));
    }

    [TestMethod]
    public void Morph_MapsBothWays()
    {
        TransitionMappingCheck.Verify(TransitionCases.Morph(), static xml => AnimationDeck.Alternate("p159 p14", " spd=\"slow\" p14:dur=\"2000\"", xml, " spd=\"slow\"", "<p:fade/>"));
    }

    [TestMethod]
    public void UnknownPreset_IsUnknown_AndStaysThroughAChange()
    {
        const string Effect = "<p15:prstTrans prst=\"somersault\" invX=\"1\"/>";
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(AnimationDeck.Alternate("p15", string.Empty, Effect, string.Empty, "<p:fade/>")), codes);
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(TransitionKind.Unknown, transition.Kind);
        Assert.AreEqual(new UnknownTransitionOptions("prstTrans", AnimationDeck.P15), transition.Options);
        CollectionAssert.Contains(codes, "PS2007");
        transition.Speed = TransitionSpeed.Slow;
        Assert.AreEqual(AnimationDeck.Alternate("p15", " spd=\"slow\"", Effect, " spd=\"slow\"", "<p:fade/>"), AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void NewerMorphMarkup_StaysWhileTheOptionIsTheSame()
    {
        const string Effect = "<p159:morph option=\"byWord\" later=\"7\"/>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(AnimationDeck.Alternate("p159 p14", string.Empty, Effect, string.Empty, "<p:fade/>")));
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(new MorphOptions(MorphGranularity.ByWord), transition.Options);
        transition.Speed = TransitionSpeed.Slow;
        Assert.AreEqual(AnimationDeck.Alternate("p159 p14", " spd=\"slow\"", Effect, " spd=\"slow\"", "<p:fade/>"), AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }
}

/// <summary>The alternate content around a transition (T20.02.05, SR-ANI-190 to SR-ANI-195, FR-ANI-310, FR-ANI-590, FR-ANI-591).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ANI-190")]
[Requirement("SR-ANI-191")]
[Requirement("SR-ANI-192")]
[Requirement("SR-ANI-193")]
[Requirement("SR-ANI-194")]
[Requirement("SR-ANI-195")]
[Requirement("FR-ANI-310")]
[Requirement("FR-ANI-590")]
[Requirement("FR-ANI-591")]
public sealed class TransitionAlternateContentTests
{
    private const string Unsupported = "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:z=\"urn:test:z\" Requires=\"z\"><p:transition spd=\"slow\"><z:spin turns=\"2\"/></p:transition></mc:Choice>";

    [TestMethod]
    public void UnsupportedChoice_ReadsTheFallback()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Unsupported + "<mc:Fallback><p:transition><p:wipe dir=\"d\"/></p:transition></mc:Fallback></mc:AlternateContent>"));
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(TransitionKind.Wipe, transition.Kind);
        transition.Set(TransitionKind.Wipe, new SideDirectionOptions(SideDirection.Up));
        Assert.AreEqual("<p:transition><p:wipe dir=\"u\"/></p:transition>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void NoSupportedChoiceAndNoFallback_IsUnknown_AndKept()
    {
        string markup = Unsupported + "</mc:AlternateContent>";
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(markup), codes);
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(TransitionKind.Unknown, transition.Kind);
        Assert.AreEqual(new UnknownTransitionOptions("spin", "urn:test:z"), transition.Options);
        CollectionAssert.Contains(codes, "PS2013");
        presentation.Slides[0].Name = "Renamed";
        Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));

        // A change of the speed keeps the effect in its choice and adds a fallback.
        transition.Speed = TransitionSpeed.Medium;
        Assert.AreEqual(
            "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:z=\"urn:test:z\" Requires=\"z\"><p:transition spd=\"med\"><z:spin turns=\"2\"/></p:transition></mc:Choice>"
            + "<mc:Fallback><p:transition spd=\"med\"><p:fade/></p:transition></mc:Fallback></mc:AlternateContent>",
            AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void EveryStaleBranch_StaysWhileNothingChanges_AndGoesWithAChange()
    {
        string markup = "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:z=\"urn:test:z\" Requires=\"z\"><p:transition><z:spin/></p:transition></mc:Choice>"
            + "<mc:Choice xmlns:p14=\"" + AnimationDeck.P14 + "\" Requires=\"p14\"><p:transition p14:dur=\"700\"><p14:warp/></p:transition></mc:Choice><mc:Fallback><p:transition><p:cut/></p:transition></mc:Fallback></mc:AlternateContent>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(markup));
        SlideTransition transition = presentation.Slides[0].Transition!;
        Assert.AreEqual(TransitionKind.Warp, transition.Kind);
        Assert.AreEqual(TimeSpan.FromMilliseconds(700), transition.Duration);
        presentation.Slides[0].Name = "Renamed";
        Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
        transition.AdvanceAfter = TimeSpan.FromSeconds(1);
        Assert.AreEqual(
            AnimationDeck.Alternate("p14", " p14:dur=\"700\" advTm=\"1000\"", "<p14:warp/>", " advTm=\"1000\"", "<p:fade/>"),
            AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void Root_GetsNoIgnorablePrefix()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
        presentation.Slides[0].GetOrCreateTransition().Set(TransitionKind.Morph);
        string text = AnimationDeck.Text(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        string root = text[text.IndexOf("<p:sld", StringComparison.Ordinal)..text.IndexOf("<p:cSld", StringComparison.Ordinal)];
        Assert.IsFalse(root.Contains("Ignorable", StringComparison.Ordinal), root);
        Assert.IsFalse(root.Contains("p159", StringComparison.Ordinal), root);
    }

    [TestMethod]
    public void BackToAnEcmaKind_NeedsNoAlternateContent()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(AnimationDeck.Alternate("p14", " spd=\"slow\" p14:dur=\"2000\"", "<p14:vortex/>", " spd=\"slow\"", "<p:fade/>")));
        SlideTransition transition = presentation.Slides[0].Transition!;
        transition.Set(TransitionKind.Push);
        transition.Duration = null;
        Assert.AreEqual("<p:transition spd=\"slow\"><p:push/></p:transition>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void RolledBackTransaction_LeavesTheFileAsItWas()
    {
        string markup = AnimationDeck.Alternate("p14", " spd=\"slow\" p14:dur=\"2000\"", "<p14:vortex/>", " spd=\"slow\"", "<p:cut/>");
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(markup));
        SlideTransition transition = presentation.Slides[0].Transition!;
        TransitionState before = transition.State;
        transition.Set(TransitionKind.Blinds);
        transition.SetState(before);
        Assert.AreEqual(markup, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void CopyOfALayout_HasItsTransitionOnce()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty, layout1: AnimationDeck.Alternate("p14", " p14:dur=\"900\"", "<p14:flash/>", string.Empty, "<p:fade/>")));
        SlideMaster master = presentation.Slides[0].Layout!.Master!;
        SlideLayout copy = PageCloner.Clone(presentation.Slides[0].Layout!);
        master.Layouts.AttachLast(copy);
        Assert.AreEqual(TransitionKind.Flash, copy.Transition!.Kind);
        using Presentation again = AnimationDeck.Load(AnimationDeck.Save(presentation));
        SlideLayout read = again.Slides[0].Layout!.Master!.Layouts[^1];
        Assert.AreEqual(TransitionKind.Flash, read.Transition!.Kind);
        Assert.AreEqual(TimeSpan.FromMilliseconds(900), read.Transition.Duration);
    }
}

/// <summary>The sounds of transitions (T20.02.06, SR-ANI-200, SR-ANI-201, FR-ANI-307).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-ANI-200")]
[Requirement("SR-ANI-201")]
[Requirement("FR-ANI-307")]
public sealed class TransitionSoundMappingTests
{
    private const string Start = "<p:sndAc><p:stSnd loop=\"1\"><p:snd r:embed=\"rId20\" name=\"tone.wav\" builtIn=\"1\"/></p:stSnd></p:sndAc>";

    [TestMethod]
    public void StartAndStop_MapBothWays()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition><p:fade/>" + Start + "</p:transition>", "<p:transition><p:sndAc><p:endSnd/></p:sndAc></p:transition>"));
        var sound = (StartTransitionSound)presentation.Slides[0].Transition!.Sound!;
        Assert.AreEqual("tone.wav", sound.Name);
        Assert.IsTrue(sound.BuiltIn);
        Assert.IsTrue(sound.Loop);
        Assert.AreEqual(BlobId.Compute(new MemoryStream(AnimationDeck.Wave)), sound.Audio);
        Assert.IsInstanceOfType<StopPreviousSound>(presentation.Slides[1].Transition!.Sound);

        presentation.Slides[0].Transition!.Sound = sound with { Loop = false, BuiltIn = false };
        presentation.Slides[1].Transition!.Sound = null;
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.AreEqual("<p:transition><p:fade/><p:sndAc><p:stSnd><p:snd r:embed=\"rId20\" name=\"tone.wav\"/></p:stSnd></p:sndAc></p:transition>", AnimationDeck.Tail(saved, RepairDeck.Slide1));
        Assert.AreEqual(string.Empty, AnimationDeck.Tail(saved, RepairDeck.Slide2));
    }

    [TestMethod]
    public void NewSound_OnTwoSlides_IsOnePart_AndTheSameEveryTime()
    {
        byte[] audio = AnimationDeck.CreateWave(9);
        byte[] first = Create();
        byte[] second = Create();
        CollectionAssert.AreEqual(first, second);
        string[] media = [.. AnimationDeck.Names(first).Where(static name => name.StartsWith("/ppt/media/", StringComparison.Ordinal) && name != AnimationDeck.Sound1)];
        Assert.HasCount(1, media);
        CollectionAssert.AreEqual(audio, AnimationDeck.Bytes(first, media[0]));
        foreach (string slide in new[] { "slide1", "slide2" })
        {
            StringAssert.Contains(AnimationDeck.Text(first, "/ppt/slides/_rels/" + slide + ".xml.rels"), media[0][(media[0].LastIndexOf('/') + 1)..], StringComparison.Ordinal);
        }

        // Both the choice and the fallback name it.
        string tail = AnimationDeck.Tail(first, RepairDeck.Slide1);
        Assert.AreEqual(3, tail.Split("name=\"new.wav\"").Length, tail);

        byte[] Create()
        {
            using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
            var sound = new StartTransitionSound(presentation.Media.Add(audio).Data, "new.wav");
            foreach (Slide slide in presentation.Slides)
            {
                slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
                slide.Transition!.Sound = sound;
            }

            // What a transition uses is not unused.
            Assert.AreEqual(0, presentation.Media.RemoveUnused());
            return AnimationDeck.Save(presentation);
        }
    }

    [TestMethod]
    public void MissingAudio_IsReported_AndKeptThroughAChange()
    {
        string sound = Start.Replace("rId20", "rId77", StringComparison.Ordinal);
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:transition><p:fade/>" + sound + "</p:transition>"), codes);
        CollectionAssert.Contains(codes, "PS2012");
        presentation.Slides[0].Transition!.Speed = TransitionSpeed.Slow;
        Assert.AreEqual("<p:transition spd=\"slow\"><p:fade/>" + sound + "</p:transition>", AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void AudioThatThePresentationDoesNotHave_IsRejected()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
        SlideTransition transition = presentation.Slides[0].GetOrCreateTransition();
        Assert.ThrowsExactly<ArgumentException>(() => transition.Sound = new StartTransitionSound(BlobId.Compute("other"u8), "x.wav"));
    }
}
