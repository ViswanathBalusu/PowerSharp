// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Reading and writing <c>p:timing</c> (T20.01, spec 20 sections 5.1 to 5.6).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-001")]
[Requirement("SR-ANI-010")]
[Requirement("SR-ANI-040")]
[Requirement("SR-ANI-060")]
[Requirement("SR-ANI-090")]
[Requirement("SR-ANI-110")]
[Requirement("SR-ANI-120")]
public sealed class TimingMappingTests
{
    private static readonly string[] s_damageCodes = ["PS2001", "PS2002", "PS2003", "PS2010", "PS2011", "PS2012", "PS2017"];

    private const string Shapes =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

    [TestMethod]
    public void UntouchedTiming_OfAChangedSlide_IsWrittenAsItWasRead()
    {
        byte[] package = AnimationDeck.Build(TimingSamples.Everything, TimingSamples.Unknown, shapes: Shapes);
        using Presentation presentation = AnimationDeck.Load(package);
        presentation.Slides[0].Name = "changed";
        presentation.Slides[1].Name = "changed";
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.AreEqual(TimingSamples.Everything, AnimationDeck.Tail(saved, RepairDeck.Slide1));
        Assert.AreEqual(TimingSamples.Unknown, AnimationDeck.Tail(saved, RepairDeck.Slide2));
    }

    [TestMethod]
    public void Everything_IsInTheModel_AndWrittenFromItAlone()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Everything, shapes: Shapes));
        SlideTiming timing = presentation.Slides[0].Timing!;
        Forget(timing);
        byte[] saved = AnimationDeck.Save(presentation);
        AssertSame(TimingSamples.Everything, AnimationDeck.Tail(saved, RepairDeck.Slide1));
        using Presentation again = AnimationDeck.Load(saved);
        Assert.IsTrue(XNode.DeepEquals(new TimingWriter().Write(timing), Forgotten(again.Slides[0].Timing!)));
    }

    [TestMethod]
    public void Everything_ReportsNothing()
    {
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Everything, shapes: Shapes), codes);
        CollectionAssert.DoesNotContain(codes.Select(static code => code[..4]).ToArray(), "PS20", string.Join(' ', codes));
    }

    [TestMethod]
    public void Values_AreRead()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Everything, shapes: Shapes));
        SlideTiming timing = presentation.Slides[0].Timing!;
        var main = (SequenceTimeNode)timing.FindNode(2)!;
        Assert.AreEqual((true, PreviousAction.SkipTimed, NextAction.Seek), (main.Concurrent, main.PreviousAction, main.NextAction));
        CommonTimeNode effect = timing.FindNode(4)!.Timing;
        Assert.AreEqual((10, EffectClass.Entrance, 8), (effect.PresetId, effect.PresetClass, effect.PresetSubtype));
        Assert.AreEqual((TimeValue.FromMilliseconds(500), RepeatCount.FromCount(2.5)), (effect.Duration, effect.RepeatCount));
        Assert.AreEqual((Ratio.FromPercent(-50), Ratio.FromPercent(20), Ratio.FromPercent(30)), (effect.Speed, effect.Accelerate, effect.Decelerate));
        Assert.AreEqual(new TextIteration(IterationUnit.Letter, true, Ratio.FromPercent(10)), effect.Iterate);
        Assert.HasCount(9, effect.EndConditions);
        Assert.AreEqual(new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All)), effect.EndSync);
        var animate = (AnimateBehavior)timing.FindNode(6)!;
        Assert.AreEqual(new ShapeTarget(2, new ParagraphRangeSubTarget(0, 1)), animate.Target);
        Assert.AreEqual(new AnimationKeyframe(KeyTime.FromFraction(0.5), new FloatVariant(0.5f), "#ppt_x+sin(2*pi*$)"), animate.Keyframes[2]);
        var color = (AnimateColorBehavior)timing.FindNode(7)!;
        Assert.AreEqual(ColorSpec.FromSrgb(0, 255, 0), color.ToColor);
        Assert.AreEqual(new RgbOffset(Ratio.FromPercent(10), Ratio.FromPercent(-20), Ratio.FromPercent(30)), color.ByOffset);
        var motion = (AnimateMotionBehavior)timing.FindNode(10)!;
        Assert.AreEqual((new SlidePoint(0.125, 0), Angle.Quarter), (motion.RotationCenter, motion.PathRotation));
        Assert.AreEqual(new ShapeTarget(2, new ChartElementSubTarget(0, 1, ChartBuildStep.PointInSeries)), ((BehaviorNode)timing.FindNode(12)!).Target);
        var sound = (SoundTarget)((MediaTimeNode)timing.FindNode(14)!).Target!;
        Assert.AreEqual((BlobIdOfWave(), "chime.wav", true), (sound.Sound, sound.Name, sound.BuiltIn));
        var video = (MediaTimeNode)timing.FindNode(17)!;
        Assert.AreEqual((MediaNodeKind.Video, true, Ratio.FromPercent(50), true, 3u, false), (video.Kind, video.FullScreen, video.Volume, video.Mute, video.NumberOfSlides, video.ShowWhenStopped));
        Assert.HasCount(6, timing.Builds);
        var text = (ParagraphBuild)timing.Builds.Find(2, 0)!;
        Assert.AreEqual((ParagraphBuildKind.Paragraph, 2u, true, false, true, TimeValue.FromMilliseconds(1000)), (text.Build, text.Level, text.AnimateBackground, text.AutoUpdateBackground, text.Reverse, text.AutoAdvance));
        Assert.AreEqual(1u, text.Templates[0].Level);
        Assert.AreEqual(new DiagramBuildProperties(DiagramBuildKind.LevelAtOnce, true), ((GraphicBuild)timing.Builds[5]).Diagram);
    }

    [TestMethod]
    public void AnEdit_ChangesOnlyWhatItSays()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Everything, shapes: Shapes));
        SlideTiming timing = presentation.Slides[0].Timing!;
        timing.FindNode(4)!.Timing.Duration = TimeValue.FromMilliseconds(750);
        ((AnimateColorBehavior)timing.FindNode(7)!).ToColor = ColorSpec.FromSrgb(0, 0, 255);
        ((AnimateBehavior)timing.FindNode(6)!).Keyframes.RemoveAt(1);
        ((SetBehavior)timing.FindNode(5)!).ToValue = new BoolVariant(true);
        string expected = TimingSamples.Everything
            .Replace("presetSubtype=\"8\" dur=\"500\"", "presetSubtype=\"8\" dur=\"750\"", StringComparison.Ordinal)
            .Replace("<p:to><a:srgbClr val=\"00FF00\"/></p:to>", "<p:to><a:srgbClr val=\"0000FF\"/></p:to>", StringComparison.Ordinal)
            .Replace("<p:tav tm=\"25000\"><p:val><p:boolVal val=\"1\"/></p:val></p:tav>", string.Empty, StringComparison.Ordinal)
            .Replace("<p:strVal val=\"visible\"/>", "<p:boolVal val=\"1\"/>", StringComparison.Ordinal);
        Assert.AreEqual(expected, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    [Requirement("FR-ANI-009")]
    public void AnEdit_KeepsWhatTheModelDoesNotKnow()
    {
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Unknown, shapes: Shapes), codes);
        SlideTiming timing = presentation.Slides[0].Timing!;
        timing.FindNode(9)!.Timing.Duration = TimeValue.FromMilliseconds(750);
        Assert.AreEqual(
            TimingSamples.Unknown.Replace("grpId=\"1\" dur=\"500\"", "grpId=\"1\" dur=\"750\"", StringComparison.Ordinal),
            AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
        CollectionAssert.Contains(codes, "PS2003");
    }

    [TestMethod]
    public void RemovedNodes_LeaveTheUnknownOnesInPlace()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Unknown, shapes: Shapes));
        SlideTiming timing = presentation.Slides[0].Timing!;
        TimeNodeList effects = timing.FindNode(3)!.Timing.Children;
        while (effects.Count > 0)
        {
            Assert.IsTrue(effects.Remove(effects[0]));
        }

        string tail = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        StringAssert.Contains(tail, "<p:childTnLst><u:n><u:o/></u:n></p:childTnLst></p:cTn><u:s1/></p:par>");
        Assert.IsTrue(timing.FindNode(2)!.Timing.Children.Remove(timing.FindNode(3)!));
        tail = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        StringAssert.Contains(tail, "</p:stCondLst><p:childTnLst><p:par><p:cTn id=\"9\"");
    }

    [TestMethod]
    [Requirement("FR-ANI-800")]
    public void ATree_BeyondALimit_IsKeptAndReadOnly()
    {
        string deep = string.Concat(Enumerable.Repeat("<p:par><p:cTn><p:childTnLst>", 70)) + "<p:par><p:cTn/></p:par>" + string.Concat(Enumerable.Repeat("</p:childTnLst></p:cTn></p:par>", 70));
        string keyframes = Timing("<p:anim><p:cBhvr><p:cTn/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cBhvr><p:tavLst>" + string.Concat(Enumerable.Repeat("<p:tav tm=\"0\"/>", 1001)) + "</p:tavLst></p:anim>");
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:timing><p:tnLst>" + deep + "</p:tnLst></p:timing>", keyframes, shapes: Shapes), codes);
        Assert.AreEqual(2, codes.Count(static code => code == "PS2008"));
        foreach (Slide slide in presentation.Slides)
        {
            Assert.IsTrue(slide.Timing!.IsReadOnly);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => slide.Timing.Root);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => slide.Timing.Builds.Add(new ParagraphBuild(2)));
            slide.Name = "changed";
        }

        Assert.AreEqual(keyframes, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide2));
    }

    [TestMethod]
    public void DamagedValues_NeverStopTheLoad()
    {
        string timing = Timing(
            "<p:par><p:cTn id=\"2\" accel=\"80000\" decel=\"80000\"><p:stCondLst><p:cond delay=\"0\"><p:tn val=\"99\"/></p:cond></p:stCondLst></p:cTn></p:par>"
            + "<p:par><p:cTn id=\"2\" spd=\"0\" dur=\"-4\"/></p:par><p:par/>"
            + "<p:set><p:cBhvr><p:cTn/><p:tgtEl><p:spTgt spid=\"77\"/></p:tgtEl></p:cBhvr></p:set>"
            + "<p:audio><p:cMediaNode vol=\"900000\" numSld=\"0\"><p:cTn/><p:tgtEl><p:sndTgt r:embed=\"rId404\"/></p:tgtEl></p:cMediaNode></p:audio>");
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(timing, shapes: Shapes), codes);
        CollectionAssert.IsSubsetOf(s_damageCodes, codes);
        TimeNodeList nodes = presentation.Slides[0].Timing!.Root.Timing.Children;
        Assert.HasCount(4, nodes);
        Assert.AreEqual(Ratio.FromPercent(50), nodes[0].Timing.Accelerate);
        presentation.Slides[0].Name = "changed";
        Assert.AreEqual(timing, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    [Requirement("SR-ANI-003")]
    [Requirement("SR-ANI-005")]
    public void EmptyAndTreelessTimings_AreKept_AndANewEmptyOneIsNotWritten()
    {
        const string Builds = "<p:timing><p:bldLst><p:bldP spid=\"2\" grpId=\"0\"/></p:bldLst></p:timing>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build("<p:timing/>", Builds, shapes: Shapes));
        _ = presentation.Slides[0].Timing!.Root;
        _ = presentation.Slides[1].Timing!.Root;
        presentation.Slides[0].Name = "changed";
        presentation.Slides[1].Name = "changed";
        byte[] saved = AnimationDeck.Save(presentation);
        Assert.AreEqual("<p:timing/>", AnimationDeck.Tail(saved, RepairDeck.Slide1));
        Assert.AreEqual(Builds, AnimationDeck.Tail(saved, RepairDeck.Slide2));
        using Presentation created = AnimationDeck.Create();
        _ = created.Slides[0].GetOrCreateTiming();
        Assert.DoesNotContain("p:timing", AnimationDeck.Text(AnimationDeck.Save(created), "/ppt/slides/slide1.xml"));
    }

    [TestMethod]
    [Requirement("SR-ANI-004")]
    [Requirement("FR-ANI-045")]
    public void ABookmarkTrigger_IsReadAndWrittenInAlternateContent()
    {
        string sequence = "<p:seq><p:cTn id=\"2\" nodeType=\"interactiveSeq\"><p:stCondLst><p:cond evt=\"onMediaBookmark\" delay=\"0\"><p:tgtEl><p14:bmkTgt spid=\"3\" bmkName=\"Here\"/></p:tgtEl></p:cond></p:stCondLst><p:childTnLst>"
            + "<p:par><p:cTn id=\"3\" grpId=\"0\"><p:childTnLst><p:set><p:cBhvr><p:cTn id=\"4\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr></p:set></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:seq>";
        const string Other = "<p:par><p:cTn id=\"5\" dur=\"1\"/></p:par>";
        string choice = Timing(sequence + Other, "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\"/></p:bldLst>");
        string Block(string choiceTiming, string fallback)
        {
            return "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:p14=\"" + AnimationDeck.P14 + "\" Requires=\"p14\">" + choiceTiming + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
        }

        string original = Block(choice, "<p:timing/>");
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(original, shapes: Shapes), codes);
        SlideTiming timing = presentation.Slides[0].Timing!;
        TimeCondition trigger = timing.FindNode(2)!.Timing.StartConditions[0];
        Assert.AreEqual(new TimeCondition(TriggerEvent.OnMediaBookmark, TimeValue.Zero, ElementReference.ForShape(3, "Here")), trigger);
        presentation.Slides[0].Name = "changed";
        Assert.AreEqual(original, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));

        timing.FindNode(5)!.Timing.Duration = TimeValue.FromMilliseconds(2);
        byte[] saved = AnimationDeck.Save(presentation);
        string changed = Other.Replace("dur=\"1\"", "dur=\"2\"", StringComparison.Ordinal);
        Assert.AreEqual(Block(choice.Replace(Other, changed, StringComparison.Ordinal), Timing(changed)), AnimationDeck.Tail(saved, RepairDeck.Slide1));

        Assert.IsTrue(timing.Root.Timing.Children.Remove(timing.FindNode(2)!));
        Assert.IsTrue(timing.Builds.Remove(timing.Builds[0]));
        Assert.AreEqual(Timing(changed), AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    [Requirement("SR-ANI-093")]
    public void Sounds_ShareTheirPart_AndSurviveTheRemovalOfUnusedMedia()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Everything, shapes: Shapes));
        SlideTiming timing = presentation.Slides[0].Timing!;
        _ = presentation.Media.RemoveUnused();
        var added = new MediaTimeNode(MediaNodeKind.Audio) { Target = new SoundTarget(BlobIdOfWave(), "again.wav") };
        timing.FindNode(4)!.Timing.SubNodes.Add(added);
        byte[] saved = AnimationDeck.Save(presentation);
        string tail = AnimationDeck.Tail(saved, RepairDeck.Slide1);
        StringAssert.Contains(tail, "<p:sndTgt r:embed=\"rId20\" name=\"again.wav\"/>");
        Assert.AreEqual(1, AnimationDeck.Names(saved).Count(static name => name.StartsWith("/ppt/media/audio", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ACopyOfALayout_HasItsAnimations()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(string.Empty, layout1: Timing("<p:animClr><p:cBhvr><p:cTn id=\"2\"/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cBhvr><p:to><a:schemeClr val=\"accent2\"/></p:to></p:animClr>")));
        SlideLayout original = presentation.Masters[0].Layouts[0];
        SlideLayout copy = presentation.Masters[0].Layouts.AddClone(original);
        ((AnimateColorBehavior)copy.Timing!.FindNode(2)!).Timing.Duration = TimeValue.FromMilliseconds(5);
        Assert.IsNull(original.Timing!.FindNode(2)!.Timing.Duration);
        byte[] saved = AnimationDeck.Save(presentation);
        string part = AnimationDeck.Names(saved).Where(static name => name.StartsWith("/ppt/slideLayouts/slideLayout", StringComparison.Ordinal)).Single(name => AnimationDeck.Text(saved, name).Contains("dur=\"5\"", StringComparison.Ordinal));
        StringAssert.Contains(AnimationDeck.Tail(saved, part), "<p:to><a:schemeClr val=\"accent2\"/></p:to>");
    }

    // Every timing of the corpus: written from the model alone it is what the file has, so nothing of it is unknown.
    [TestMethod]
    [DynamicData(nameof(CorpusDecks))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void TimingsOfTheCorpus_AreInTheModel(string id)
    {
        PowerSharp.Testing.Corpus.CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var presentation = Presentation.Load(file.ReadAllBytes());
        var differences = new List<string>();
        int number = 0;
        foreach (SlideBase page in presentation.Slides.Cast<SlideBase>().Concat(presentation.Masters).Concat(presentation.Masters.SelectMany(static master => master.Layouts)))
        {
            number++;
            if (PageAnimationMapper.TimingOf(page) is not { IsReadOnly: false, Loaded: { } loaded } timing)
            {
                continue;
            }

            XElement merged = new TimingWriter().Write(timing)!;
            if (merged.Elements().Any())
            {
                Differ(loaded.Element, merged, number + " merged", differences);
            }

            XElement? alone = Forgotten(timing);
            if (alone is not null)
            {
                Differ(loaded.Element, alone, number + " alone", differences);
            }
        }

        Assert.AreEqual(string.Empty, string.Join(" | ", differences.Distinct().Take(20)));
    }

    public static IEnumerable<string> CorpusDecks()
    {
        return CorpusApi.Query("not hostile and not malformed").Where(static file => file.Format is "pptx" or "pptm" or "potx" or "ppsx").Select(static file => file.Id);
    }

    private static PowerSharp.Primitives.Blobs.BlobId BlobIdOfWave()
    {
        return PowerSharp.Primitives.Blobs.BlobId.Compute(AnimationDeck.Wave);
    }

    private static string Timing(string children, string builds = "")
    {
        return "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" nodeType=\"tmRoot\"><p:childTnLst>" + children + "</p:childTnLst></p:cTn></p:par></p:tnLst>" + builds + "</p:timing>";
    }

    private static XElement? Forgotten(SlideTiming timing)
    {
        Forget(timing);
        return new TimingWriter().Write(timing);
    }

    // Lets the model forget what it was read from, so that the writer has the values only.
    private static void Forget(SlideTiming timing)
    {
        timing.Loaded = null;
        if (timing.HasRoot)
        {
            Forget(timing.Root);
        }

        foreach (BuildEntry entry in timing.Builds)
        {
            entry.ReadFrom = null;
            foreach (ParagraphBuildTemplate template in (entry as ParagraphBuild)?.Templates ?? Enumerable.Empty<ParagraphBuildTemplate>())
            {
                template.ReadFrom = null;
                Forget(template.Effect);
            }
        }
    }

    private static void Forget(TimeNode node)
    {
        node.ReadFrom = null;
        foreach (TimeNode child in (node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).Concat(node.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()))
        {
            Forget(child);
        }
    }

    private static void AssertSame(string expected, string actual)
    {
        var differences = new List<string>();
        Differ(Load(expected), Load(actual), string.Empty, differences);
        Assert.AreEqual(string.Empty, string.Join(" | ", differences));
    }

    private static XElement Load(string xml)
    {
        return XElement.Parse(xml.Insert("<p:timing".Length, " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\""));
    }

    // Compares without the order of attributes. A color is written later, and a node of the file without an ID gets one.
    private static void Differ(XElement expected, XElement actual, string path, List<string> differences)
    {
        path += "/" + expected.Name.LocalName;
        if (expected.Name != actual.Name)
        {
            if (actual.Name != TimingXml.Color)
            {
                differences.Add(path + ": " + actual.Name.LocalName);
            }

            return;
        }

        foreach (XAttribute attribute in expected.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name != TimingXml.Embed))
        {
            string? value = actual.Attribute(attribute.Name)?.Value;
            if (value != attribute.Value && !SameNumber(value, attribute.Value))
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"{path}@{attribute.Name}: {attribute.Value} -> {value}"));
            }
        }

        differences.AddRange(actual.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && expected.Attribute(attribute.Name) is null && !(expected.Name == TimingXml.CommonNode && attribute.Name == "id")).Select(attribute => path + "@" + attribute.Name + ": added " + attribute.Value));
        XElement[] children = [.. expected.Elements()];
        XElement[] others = [.. actual.Elements()];
        if (children.Length != others.Length)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"{path}: {string.Join(' ', children.Select(static child => child.Name.LocalName))} -> {string.Join(' ', others.Select(static child => child.Name.LocalName))}"));
            return;
        }

        for (int i = 0; i < children.Length; i++)
        {
            Differ(children[i], others[i], path, differences);
        }

        if (children.Length == 0 && expected.Value != actual.Value)
        {
            differences.Add(path + ": text " + actual.Value);
        }
    }

    private static bool SameNumber(string? left, string right)
    {
        return (left, right) is ("1", "true") or ("0", "false") || (float.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out float a) && float.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out float b) && a.Equals(b));
    }
}
