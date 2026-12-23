// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;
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
    [DataRow(EffectClass.Entrance, 100)]
    [DataRow(EffectClass.Exit, 100)]
    [DataRow(EffectClass.Emphasis, 30)]
    [DataRow(EffectClass.MotionPath, 65)]
    [DataRow(EffectClass.MediaCall, 3)]
    [DataRow(EffectClass.OleVerb, 2)]
    [Requirement("FR-ANI-178")]
    [Requirement("FR-ANI-282")]
    public void EveryTemplate_GivesWhatPowerPointWrote(EffectClass effectClass, int atLeast)
    {
        (EffectPreset Preset, EffectSubtypeInfo Subtype, string Source)[] effects = [.. EffectPresets.All.Where(preset => preset.Key.Class == effectClass && preset.Template is not null)
            .SelectMany(static preset => preset.Subtypes.Where(static subtype => subtype.HasTemplate).Select(subtype => (preset, subtype, subtype.Source)))];

        Compare(effects);
        Assert.IsGreaterThanOrEqualTo(atLeast, effects.Length);
    }

    [TestMethod]
    [Requirement("FR-ANI-178")]
    public void EveryEntranceAndEveryExit_CanBeCreated()
    {
        IEnumerable<EffectPreset> presets = EffectPresets.All.Where(static preset => preset.Key is { Class: EffectClass.Entrance or EffectClass.Exit, PresetId: not 0 });
        Assert.IsEmpty(presets.Where(static preset => preset.Template is null || preset.Subtypes.Any(static subtype => !subtype.HasTemplate)));
    }

    // Blink is a preset of the binary format that no way of PowerPoint 2019 creates; the custom presets stand for effects of a file.
    [TestMethod]
    [Requirement("FR-ANI-178")]
    public void EveryOtherPreset_CanBeCreated()
    {
        string[] missing = [.. EffectPresets.All.Where(static preset => preset.Template is null && preset.Key.Class is not (EffectClass.Entrance or EffectClass.Exit))
            .Select(static preset => preset.Key.Class + " " + preset.Name)];
        Assert.AreEqual("Emphasis custom, Emphasis blink, MediaCall custom", string.Join(", ", missing));
    }

    // The same effects with another color or font than that of the preset.
    [TestMethod]
    [Requirement("FR-ANI-283")]
    public void AChosenColorOrFont_IsWrittenAsPowerPointWritesIt()
    {
        byte[] package = PresetDecks.ReadAllBytes("animations-emphasis-options");
        using Presentation presentation = TimingParts.Load(package);
        var problems = new List<string>();
        foreach (Slide slide in presentation.Slides)
        {
            MainSequence sequence = slide.Timing!.MainSequence;
            AnimationEffect effect = sequence.Effects.Single();
            (EffectPresetKey key, EffectTrigger trigger) = (effect.Preset, effect.Trigger);
            EffectOptions options = slide.Name!.EndsWith("-font", StringComparison.Ordinal)
                ? new EffectOptions { FontName = "Arial" }
                : new EffectOptions { Color = ColorSpec.FromSrgb(255, 0, 0) };
            if (!effect.MatchesTemplate)
            {
                problems.Add(slide.Name + ": does not match the template");
            }

            Shape shape = slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!;
            sequence.Clear();
            _ = sequence.AddEffect(shape, key, trigger, options);
        }

        SortedDictionary<string, XElement> written = TimingParts.Read(package);
        SortedDictionary<string, XElement> saved = TimingParts.Read(TimingParts.Save(presentation));
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            string part = "ppt/slides/slide" + (i + 1) + ".xml";
            (XElement expected, XElement actual) = (written[part], saved[part]);
            PresetDecks.WithoutIds(expected);
            PresetDecks.WithoutIds(actual);
            if (!XNode.DeepEquals(expected, actual))
            {
                problems.Add(presentation.Slides[i].Name + ": " + PresetDecks.FirstDifference(expected, actual));
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        Assert.IsGreaterThanOrEqualTo(12, presentation.Slides.Count);
    }

    // PowerPoint writes the same path for a shape of 480 by 240 points as for one of 240 by 120.
    [TestMethod]
    [Requirement("FR-ANI-233")]
    public void ThePath_DoesNotDependOnTheSizeOfTheShape()
    {
        Compare([.. "right arcdown circle turndown".Split(' ').Select(static name =>
        {
            EffectPreset preset = EffectPresets.All.Single(preset => preset.Subtypes.Any(subtype => subtype.Source == "animations-paths/" + name));
            return (preset, preset.Subtypes[0], "animations-paths/" + name + "-large");
        })]);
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

    // Each effect is the only one of the slide that its source names, and is replaced by a new one of the same preset.
    private static void Compare((EffectPreset Preset, EffectSubtypeInfo Subtype, string Source)[] effects)
    {
        var problems = new List<string>();
        foreach (IGrouping<string, (EffectPreset Preset, EffectSubtypeInfo Subtype, string Source)> deck in effects.GroupBy(static effect => effect.Source.Split('/')[0]))
        {
            byte[] package = PresetDecks.ReadAllBytes(deck.Key);
            using Presentation presentation = TimingParts.Load(package);
            var slides = presentation.Slides.ToDictionary(static slide => slide.Name!, StringComparer.Ordinal);
            foreach ((EffectPreset preset, EffectSubtypeInfo subtype, string source) in deck)
            {
                Slide slide = slides[source.Split('/')[1]];
                if (Replace(slide, preset, subtype) is { } problem)
                {
                    problems.Add(source + ": " + problem);
                }
            }

            SortedDictionary<string, XElement> written = TimingParts.Read(package);
            SortedDictionary<string, XElement> saved = TimingParts.Read(TimingParts.Save(presentation));
            foreach ((EffectPreset preset, _, string source) in deck)
            {
                string part = "ppt/slides/slide" + (presentation.Slides.IndexOf(slides[source.Split('/')[1]]) + 1) + ".xml";
                (XElement expected, XElement actual) = (written[part], saved[part]);
                PresetDecks.WithoutIds(expected);
                PresetDecks.WithoutIds(actual);

                // The custom path is an edited preset in PowerPoint, and keeps its number.
                if (IsCustomPath(preset))
                {
                    expected.Descendants().Attributes("presetID").Single().Value = "0";
                }

                // Setting a verb in PowerPoint also added an entrance, which was deleted again, so that its group number is one too high.
                if (preset.Key.Class == EffectClass.OleVerb)
                {
                    foreach (XAttribute group in expected.Descendants().Concat(actual.Descendants()).Attributes("grpId"))
                    {
                        group.Value = "0";
                    }
                }

                if (!XNode.DeepEquals(expected, actual))
                {
                    problems.Add(source + ": " + PresetDecks.FirstDifference(expected, actual));
                }
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
    }

    private static string? Replace(Slide slide, EffectPreset preset, EffectSubtypeInfo subtype)
    {
        MainSequence sequence = slide.Timing!.MainSequence;
        AnimationEffect effect = sequence.Effects.Single();
        EffectPresetKey key = preset.Key with { Subtype = subtype.Id };
        TimeSpan? duration = effect.Timing.Duration;
        string? problem = null;
        MotionPath? path = null;
        if (IsCustomPath(preset))
        {
            path = effect.Behaviors.OfType<AnimateMotionBehavior>().Single().Path;
        }
        else
        {
            problem = effect.Preset != key ? "the slide has " + effect.Preset
                : !effect.MatchesTemplate ? "the effect of the file does not match the template"
                : !preset.DefaultDuration!.Value.IsIndefinite && duration != preset.DefaultDuration.Value.Time ? "duration " + duration
                : null;
        }

        Shape shape = slide.Shapes.FindById(((ShapeTarget)effect.Target!).ShapeId)!;
        EffectTrigger trigger = effect.Trigger;
        sequence.Clear();
        _ = sequence.AddEffect(shape, key, trigger, path is null ? null : new EffectOptions { Path = path });
        return problem;
    }

    private static bool IsCustomPath(EffectPreset preset)
    {
        return preset.Key is { Class: EffectClass.MotionPath, PresetId: 0 };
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
