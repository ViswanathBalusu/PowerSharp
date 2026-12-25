// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Conformance;
using PowerSharp.Transitions;

namespace PowerSharp.Integration.Tests.Animation;

/// <summary>
/// The decks of the PowerPoint check (TR-ANI-004): every preset that has a template, every transition kind with every option value, and every kind of build. The name of a slide says what is on it.
/// </summary>
internal static class CheckDecks
{
    private static readonly EffectPresetKey s_fade = new(EffectClass.Entrance, 10);

    /// <summary>Fails the test when a part of a deck is not valid. The test is inconclusive without the schemas, so this comes last.</summary>
    /// <remarks>
    /// The schema of diagrams gives <c>r:blip</c> an empty default. The validator of .NET reports it as an error where a document does not declare the prefix <c>r</c>, but XSD has no such rule, so these findings do not count.
    /// </remarks>
    public static void AssertValid(byte[] package)
    {
        using var stream = new MemoryStream(package, writable: false);
        SchemaValidationResult result = new SchemaValidator(SchemaAssert.RequireSchemas()).Validate(stream);
        string[] findings = [.. result.Findings.Select(static finding => finding.ToString()!).Where(static finding => !finding.Contains("relationships:blip' for element", StringComparison.Ordinal))];
        Assert.IsEmpty(findings);
    }

    /// <summary>Makes a slide for each preset and subtype with a template, except the verbs of embedded objects, which need an object of another program.</summary>
    public static Presentation Presets()
    {
        var deck = Presentation.Create();
        byte[] sound = CreateWave(8000);
        foreach (EffectPreset preset in EffectPresets.All.Where(static preset => preset.Template is not null && preset.Key.Class != EffectClass.OleVerb))
        {
            foreach (EffectSubtypeInfo subtype in preset.Subtypes.Where(static subtype => subtype.HasTemplate))
            {
                Slide slide = AddSlide(deck, preset.Key.Class + " " + preset.Name + " " + subtype.Name);
                Shape target = preset.Key.Class == EffectClass.MediaCall
                    ? slide.Shapes.Shapes.AddAudio(sound, Box(100, 100, 60, 60), "audio/wav")
                    : AddText(slide, "Text", 100);
                EffectOptions? options = preset.Key is { Class: EffectClass.MotionPath, PresetId: 0 } ? new EffectOptions { Path = MotionPath.Parse("M 0 0 L 0.25 0.1") } : null;
                _ = slide.GetOrCreateTiming().MainSequence.AddEffect(target, preset.Key with { Subtype = subtype.Id }, EffectTrigger.OnClick, options);
            }
        }

        return deck;
    }

    /// <summary>Makes a slide for each transition kind and each combination of its options.</summary>
    public static Presentation Transitions()
    {
        var deck = Presentation.Create();
        foreach (TransitionKind kind in Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)))
        {
            foreach (TransitionOptions? options in ListOptions(kind))
            {
                Slide slide = AddSlide(deck, kind + " " + options);
                _ = AddText(slide, kind.ToString(), 100);
                slide.GetOrCreateTransition().Set(kind, options);
            }
        }

        return deck;
    }

    /// <summary>Makes a slide for each build of a text, a chart and a diagram, and for each kind of trigger, sound, after-animation and timing setting.</summary>
    public static Presentation Builds()
    {
        var deck = Presentation.Create();
        for (int level = 1; level <= ShapeTextBuild.MaxLevel; level++)
        {
            TextBuild(AddSlide(deck, "Text by level " + level)).ShowByLevel(level);
        }

        TextBuild(AddSlide(deck, "Text all paragraphs")).ShowAllParagraphsAtOnce();
        TextBuild(AddSlide(deck, "Text as one object")).ShowAsOneObject();
        ShapeTextBuild reversed = TextBuild(AddSlide(deck, "Text reversed"));
        reversed.ShowByLevel();
        reversed.Reverse = true;
        foreach (IterationUnit unit in Enum.GetValues<IterationUnit>())
        {
            Add(AddSlide(deck, "Iterate " + unit), new EffectOptions { TextIteration = new TextIteration(unit, false, Ratio.FromFraction(0.1)) });
        }

        foreach (ChartBuildKind kind in Enum.GetValues<ChartBuildKind>())
        {
            Slide slide = AddSlide(deck, "Chart " + kind);
            ChartFrame chart = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(100, 100, 480, 320));
            _ = slide.GetOrCreateTiming().MainSequence.AddEffects(chart, kind, s_fade, EffectTrigger.OnClick);
        }

        foreach (DiagramBuildKind kind in Enum.GetValues<DiagramBuildKind>())
        {
            Slide slide = AddSlide(deck, "Diagram " + kind);
            SmartArtFrame diagram = slide.Shapes.Shapes.AddSmartArt(Box(100, 100, 480, 320));
            _ = slide.GetOrCreateTiming().MainSequence.AddEffects(diagram, kind, s_fade, EffectTrigger.OnClick);
        }

        Add(AddSlide(deck, "After dim"), new EffectOptions { AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(128, 128, 128)) });
        Add(AddSlide(deck, "After hide"), new EffectOptions { AfterAnimation = AfterAnimation.HideAfterAnimation });
        Add(AddSlide(deck, "After hide on click"), new EffectOptions { AfterAnimation = AfterAnimation.HideOnNextClick });
        Add(AddSlide(deck, "Sound"), new EffectOptions { Sound = new StartEffectSound(deck.Media.Add(CreateWave(800)).Data, "tone.wav") });
        Add(AddSlide(deck, "Sound stop"), new EffectOptions { Sound = new StopPreviousEffectSound() });

        Slide order = AddSlide(deck, "Triggers");
        AnimationSequence main = order.GetOrCreateTiming().MainSequence;
        AutoShape first = AddText(order, "First", 60);
        _ = main.AddEffect(first, s_fade, EffectTrigger.OnClick);
        _ = main.AddEffect(AddText(order, "Second", 160), s_fade, EffectTrigger.WithPrevious);
        _ = main.AddEffect(AddText(order, "Third", 260), s_fade, EffectTrigger.AfterPrevious);
        _ = order.Timing!.AddInteractiveSequence(first).AddEffect(AddText(order, "Fourth", 360), s_fade, EffectTrigger.OnClick);

        Slide marks = AddSlide(deck, "Bookmark");
        AudioFrame media = marks.Shapes.Shapes.AddAudio(CreateWave(16000), Box(100, 100, 60, 60), "audio/wav");
        MediaBookmark bookmark = media.AddBookmark("Bookmark 1", TimeSpan.FromSeconds(1));
        _ = marks.GetOrCreateTiming().AddBookmarkSequence(media, bookmark).AddEffect(AddText(marks, "Marked", 260), s_fade, EffectTrigger.OnClick);

        Slide timed = AddSlide(deck, "Timing");
        EffectTiming timing = Add(timed, null).Timing;
        timing.Delay = TimeSpan.FromMilliseconds(500);
        timing.Duration = TimeSpan.FromSeconds(2);
        timing.Repeat = EffectRepeat.Count(3);
        timing.AutoReverse = true;
        timing.Accelerate = timing.Decelerate = Ratio.FromFraction(0.25);
        timing.Rewind = true;
        return deck;
    }

    /// <summary>Lists the options of a kind: each combination of the values of its record.</summary>
    public static IReadOnlyList<TransitionOptions?> ListOptions(TransitionKind kind)
    {
        using var deck = Presentation.Create();
        SlideTransition probe = deck.Slides.Add(deck.Layouts[0]).GetOrCreateTransition();
        probe.Set(kind);
        ConstructorInfo constructor = probe.Options.GetType().GetConstructors().Single();
        IEnumerable<object[]> rows = [[]];
        foreach (ParameterInfo parameter in constructor.GetParameters())
        {
            object[] values = parameter.ParameterType == typeof(bool) ? [false, true]
                : parameter.ParameterType == typeof(int) ? [1, 2, 3, 4, 8]
                : [.. Enum.GetValuesAsUnderlyingType(parameter.ParameterType).Cast<object>().Select(value => Enum.ToObject(parameter.ParameterType, value))];
            rows = [.. rows.SelectMany(row => values.Select(value => (object[])[.. row, value]))];
        }

        return [.. rows.Select(row => (TransitionOptions)constructor.Invoke(row))];
    }

    private static Slide AddSlide(Presentation deck, string name)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        slide.Name = name;
        return slide;
    }

    private static AutoShape AddText(Slide slide, string text, double y)
    {
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Box(100, y, 320, 80), text);
        shape.Name = text.Split('\n')[0];
        return shape;
    }

    private static ShapeTextBuild TextBuild(Slide slide)
    {
        AutoShape shape = AddText(slide, "One\nTwo\nThree\nFour\nFive", 100);
        for (int i = 1; i < 5; i++)
        {
            shape.TextBody!.Paragraphs[i].Properties.Level = i;
        }

        return slide.GetOrCreateTiming().MainSequence.AddEffect(shape, s_fade, EffectTrigger.OnClick).TextBuild!;
    }

    private static AnimationEffect Add(Slide slide, EffectOptions? options)
    {
        return slide.GetOrCreateTiming().MainSequence.AddEffect(AddText(slide, "Two words", 100), s_fade, EffectTrigger.OnClick, options);
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    // Silence, 8000 samples of 8 bits a second.
    private static byte[] CreateWave(int samples)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((short)1);
        writer.Write((short)8);
        writer.Write("data"u8);
        writer.Write(samples);
        writer.Write([.. Enumerable.Repeat((byte)128, samples)]);
        writer.Flush();
        return stream.ToArray();
    }
}
