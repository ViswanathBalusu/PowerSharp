// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Animation;

/// <summary>Effects that PowerSharp creates against the ones that PowerPoint wrote into the decks that the templates come from (T20.10.04 to T20.10.07, TR-ANI-005).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-ANI-005")]
[Requirement("FR-ANI-173")]
[Requirement("FR-ANI-174")]
[Requirement("FR-ANI-177")]
[Requirement("FR-ANI-283")]
[Requirement("FR-ANI-284")]
public sealed class PresetTemplateConformanceTests
{
    [TestMethod]
    [DataRow(EffectClass.Entrance, 35)]
    [DataRow(EffectClass.Exit, 21)]
    [DataRow(EffectClass.Emphasis, 7)]
    [DataRow(EffectClass.MotionPath, 14)]
    public void EveryTemplate_GivesWhatPowerPointWrote(EffectClass effectClass, int atLeast)
    {
        int count = 0;
        var problems = new List<string>();
        foreach (EffectPreset preset in EffectPresets.All.Where(preset => preset.Key.Class == effectClass && preset.Template is not null))
        {
            foreach (EffectSubtypeInfo subtype in preset.Subtypes.Where(static subtype => subtype.HasTemplate))
            {
                count++;
                Compare(preset, subtype, subtype.Source, problems);
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        Assert.IsGreaterThanOrEqualTo(atLeast, count);
    }

    // PowerPoint writes the same path for a shape of 480 by 240 points as for one of 240 by 120.
    [TestMethod]
    [Requirement("FR-ANI-233")]
    [DataRow("right")]
    [DataRow("arcdown")]
    [DataRow("circle")]
    [DataRow("turndown")]
    public void ThePath_DoesNotDependOnTheSizeOfTheShape(string name)
    {
        EffectPreset preset = EffectPresets.All.Single(preset => preset.Subtypes.Any(subtype => subtype.Source == "path-" + name));
        var problems = new List<string>();
        Compare(preset, preset.Subtypes[0], "path-" + name + "-large", problems);
        Assert.AreEqual(string.Empty, string.Join("\n", problems));
    }

    // The effect of a chart as one object, in a deck that PowerPoint saved (corpus/animation/timing/README.md).
    [TestMethod]
    public void AChart_IsAnimatedAsOneObject()
    {
        byte[] package = PresetDecks.ReadAllBytes("animations-chart-builds");
        using Presentation presentation = TimingParts.Load(package);
        Slide slide = presentation.Slides[4];
        MainSequence sequence = slide.Timing!.MainSequence;
        AnimationEffect effect = sequence.Effects.Single();
        Shape chart = slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!;
        (EffectPresetKey preset, EffectTrigger trigger, TimeSpan? duration) = (effect.Preset, effect.Trigger, effect.Timing.Duration);
        sequence.Clear();
        Assert.IsEmpty(slide.Timing.Builds);
        _ = sequence.AddEffect(chart, preset, trigger, new EffectOptions { Duration = duration });

        XElement expected = TimingParts.Read(package)["ppt/slides/slide5.xml"];
        XElement actual = TimingParts.Read(TimingParts.Save(presentation))["ppt/slides/slide5.xml"];
        PresetDecks.WithoutIds(expected);
        PresetDecks.WithoutIds(actual);
        Assert.IsTrue(XNode.DeepEquals(expected, actual), PresetDecks.FirstDifference(expected, actual));
    }

    private static void Compare(EffectPreset preset, EffectSubtypeInfo subtype, string source, List<string> problems)
    {
        byte[] package = PresetDecks.ReadAllBytes(source);
        EffectPresetKey key = preset.Key with { Subtype = subtype.Id };
        bool isCustomPath = key is { Class: EffectClass.MotionPath, PresetId: 0 };
        string name = preset.DisplayName + " " + subtype.Name + " (" + source + "): ";
        using Presentation presentation = TimingParts.Load(package);

        // The custom path is an edited preset in PowerPoint, and keeps its number.
        (Slide Slide, AnimationEffect Effect) found = presentation.Slides.Where(static slide => slide.Timing is not null).SelectMany(static slide => slide.Timing!.MainSequence.Effects.Select(effect => (slide, effect)))
            .FirstOrDefault(candidate => isCustomPath || candidate.effect.Preset == key);
        if (found.Effect is null)
        {
            problems.Add(name + "the deck has no such effect");
            return;
        }

        if (!isCustomPath && !found.Effect.MatchesTemplate)
        {
            problems.Add(name + "the effect of the file does not match the template");
        }

        TimeSpan? duration = isCustomPath || preset.DefaultDuration!.Value.IsIndefinite ? found.Effect.Timing.Duration : preset.DefaultDuration.Value.Time;
        if (found.Effect.Timing.Duration != duration)
        {
            problems.Add(name + "duration " + found.Effect.Timing.Duration);
        }

        string part = "ppt/slides/slide" + (presentation.Slides.IndexOf(found.Slide) + 1) + ".xml";
        XElement expected = TimingParts.Read(package)[part];
        int effects = found.Slide.Timing!.MainSequence.Effects.Count;
        Shape shape = found.Slide.Shapes.FindById(((ShapeTarget)found.Effect.Target!).ShapeId)!;
        MotionPath? path = isCustomPath ? found.Effect.Behaviors.OfType<AnimateMotionBehavior>().Single().Path : null;
        EffectTrigger trigger = found.Effect.Trigger;
        found.Slide.Timing.MainSequence.Clear();
        _ = found.Slide.Timing.MainSequence.AddEffect(shape, key, trigger, path is null ? null : new EffectOptions { Path = path });
        XElement actual = TimingParts.Read(TimingParts.Save(presentation))[part];
        if (effects > 1)
        {
            expected = EffectOf(expected, key);
            actual = EffectOf(actual, key);
        }

        PresetDecks.WithoutIds(expected);
        PresetDecks.WithoutIds(actual);
        if (isCustomPath)
        {
            expected.Descendants().Attributes("presetID").Single().Value = "0";
        }

        if (!XNode.DeepEquals(expected, actual))
        {
            problems.Add(name + PresetDecks.FirstDifference(expected, actual));
        }
    }

    private static XElement EffectOf(XElement timing, EffectPresetKey key)
    {
        return timing.Descendants(TimingParts.P + "cTn").First(node => (int?)node.Attribute("presetID") == key.PresetId && (int?)node.Attribute("presetSubtype") == key.Subtype);
    }
}

/// <summary>The decks of the corpus that the preset catalog comes from.</summary>
internal static class PresetDecks
{
    public static byte[] ReadAllBytes(string name)
    {
        CorpusFile? file = Find(name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    public static CorpusFile? Find(string name)
    {
        return Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
    }

    /// <summary>Takes the IDs of the nodes out, which follow the document order, except where they name a node.</summary>
    public static void WithoutIds(XElement timing)
    {
        var places = timing.Descendants(TimingParts.P + "cTn").Attributes("id").Select(static (id, place) => (id.Value, Place: "#" + place)).ToDictionary(static pair => pair.Value, static pair => pair.Place, StringComparer.Ordinal);
        foreach (XElement target in timing.Descendants(TimingParts.P + "tn"))
        {
            target.SetAttributeValue("val", places[target.Attribute("val")!.Value]);
        }

        foreach (XElement node in timing.Descendants(TimingParts.P + "cTn"))
        {
            node.SetAttributeValue("id", null);
        }
    }

    public static string FirstDifference(XElement expected, XElement actual)
    {
        XElement[] children = [.. expected.Elements()];
        XElement[] others = [.. actual.Elements()];
        string own = Head(expected);
        if (own != Head(actual) || children.Length != others.Length || (children.Length == 0 && expected.Value != actual.Value))
        {
            return "expected " + own + " with " + string.Join(' ', children.Select(static child => child.Name.LocalName)) + expected.Value + ", got " + Head(actual) + " with " + string.Join(' ', others.Select(static child => child.Name.LocalName)) + actual.Value;
        }

        for (int i = 0; i < children.Length; i++)
        {
            if (!XNode.DeepEquals(children[i], others[i]))
            {
                return expected.Name.LocalName + "/" + FirstDifference(children[i], others[i]);
            }
        }

        return "order of attributes";
    }

    private static string Head(XElement element)
    {
        return "<" + element.Name.LocalName + string.Concat(element.Attributes().Select(static attribute => " " + attribute.Name.LocalName + "=" + attribute.Value)) + ">";
    }
}
