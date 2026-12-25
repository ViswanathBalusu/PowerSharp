// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>Filters of <c>p:animEffect</c> (T20.27.05, TR-ANI-009): <see cref="FilterSpec"/>. What parses keeps its text, and its canonical form parses to the same filter.</summary>
internal sealed class AnimationFilterTarget : IFuzzTarget
{
    public string Name => "animation-filter";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds("fade", "wipe(left)", "blinds(horizontal);fade", "wheel(4)", " slide( fromTop ) ; image ", "barn(inVertical)", "unknown(x)", "prst");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "blinds", "box", "checkerboard", "circle", "diamond", "dissolve", "fade", "slide", "plus", "barn", "randombar", "strips", "wedge", "wheel", "wipe", "image", "(", ")", ";", ",", " ",
        "horizontal", "vertical", "in", "out", "across", "down", "fromLeft", "inHorizontal", "downLeft", "left", "up", "1", "8", "99999999999",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        string text = TextInput.Decode(input);
        if (!FilterSpec.TryParse(text, out FilterSpec? filter, out FilterParseError error))
        {
            return new FuzzRunResult(0, TextInput.SyntaxErrorAt(error.Position));
        }

        string canonical = filter.ToCanonicalString();
        if (!FilterSpec.TryParse(canonical, out FilterSpec? again) || again.ToCanonicalString() != canonical || again.Kind != filter.Kind || filter.RawText != text)
        {
            throw new InvalidOperationException("A filter does not keep its text, or its canonical form is another filter: " + canonical);
        }

        return new FuzzRunResult(filter.Items.Count, filter.IsSupported ? TextInput.Ok : "unsupported", canonical);
    }
}

/// <summary>
/// The timing reader (T20.27.05, TR-ANI-009, FR-ANI-812): the input is the <c>p:timing</c> of a slide with a text shape and a second shape. A load that refuses the deck ends the run with a
/// <see cref="PowerSharpException"/>, which the oracle accepts. A timing that loads is evaluated at some moments, written from the model, and read again with the same nodes and builds.
/// </summary>
internal sealed partial class TimingReaderTarget : IFuzzTarget
{
    private const string PartName = "ppt/slides/slide1.xml";
    private const string End = "</p:sld>";

    private static readonly byte[] s_deck = BuildDeck();

    public string Name => "animation-timing";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = BuildSeeds();

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<p:par>", "<p:seq>", "<p:excl>", "<p:cTn id=\"1\"", "<p:childTnLst>", "<p:subTnLst>", "<p:stCondLst>", "<p:endCondLst>", "<p:endSync>", "<p:cond delay=\"", "evt=\"onBegin\"", "<p:tn val=\"", "<p:iterate type=\"lt\">", "<p:tmPct val=\"",
        "<p:anim calcmode=\"lin\"", "<p:animClr", "<p:animEffect filter=\"", "<p:animMotion path=\"", "<p:animRot by=\"", "<p:animScale>", "<p:set>", "<p:cmd type=\"call\" cmd=\"", "<p:tavLst>", "<p:tav tm=\"", "<p:spTgt spid=\"4\"/>",
        "<p:txEl>", "<p:pRg st=\"0\" end=\"4294967295\"/>", "<p:bldLst>", "<p:bldP spid=\"4\" grpId=\"0\"", "indefinite", "repeatCount=\"", "autoRev=\"1\"", "dur=\"0\"", "2147483647", "-1", "nodeType=\"mainSeq\"", "presetID=\"",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider };
        using var presentation = Presentation.Load(new MemoryStream(Insert(input), writable: false), options);
        if (presentation.Slides.Count == 0)
        {
            // The markup of the slide is damaged, and the reader left it out.
            return new FuzzRunResult(0, "damaged");
        }

        if (presentation.Slides[0].Timing is not { } timing)
        {
            return new FuzzRunResult(0, "empty");
        }

        string states = Evaluate(presentation.Slides[0], scope);
        if (timing.IsReadOnly || !timing.HasRoot)
        {
            return new FuzzRunResult(0, timing.IsReadOnly ? "read-only" : "no-root", ZipFuzz.HashOf(states));
        }

        // A change at the root makes the writer write the tree from the model.
        timing.Root.Timing.TimeFilter = "0,0; 1,1";
        string first = Describe(timing);
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var again = Presentation.Load(saved, options);
        string second = again.Slides[0].Timing is { } read ? Describe(read) : "no timing";
        if (first != second)
        {
            throw new InvalidOperationException("The saved timing differs from the loaded one: " + first + " then " + second);
        }

        // The kinds of nodes tell the engine that an input is a new one.
        string kinds = string.Join(' ', first.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split(' ')[0]).Distinct().Order(StringComparer.Ordinal));
        return new FuzzRunResult(first.Count(static c => c == '\n'), TextInput.Ok + " " + kinds, ZipFuzz.HashOf(first + states));
    }

    private static string Evaluate(Slide slide, OperationScope scope)
    {
        var timeline = SlideTimeline.Compile(slide, new TimelineOptions { Limits = scope.Limits });
        var text = new StringBuilder();
        for (int step = 0; step <= Math.Min(timeline.ClickCount, 3); step++)
        {
            foreach (double seconds in new[] { 0, 0.3, 5 })
            {
                SlideAnimationState state = timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromSeconds(seconds)));
                foreach ((uint id, TargetAnimationState shape) in state.Shapes.OrderBy(static entry => entry.Key))
                {
                    if (!double.IsFinite(shape.Offset.X) || !double.IsFinite(shape.Offset.Y) || !double.IsFinite(shape.ScaleX) || !double.IsFinite(shape.ScaleY) || shape.Opacity is not (>= 0 and <= 1))
                    {
                        throw new InvalidOperationException("A state is not finite, or its opacity is not from 0 to 1.");
                    }

                    _ = text.Append(CultureInfo.InvariantCulture, $"{step} {seconds} {id} {shape.IsVisible} {shape.Offset} {shape.ScaleX} {shape.ScaleY} {shape.Opacity}\n");
                }
            }
        }

        return text.ToString();
    }

    private static string Describe(SlideTiming timing)
    {
        var text = new StringBuilder();
        var open = new Stack<TimeNode>([timing.Root]);
        while (open.TryPop(out TimeNode? node))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{node.GetType().Name} {node.Timing.Duration} {node.Timing.RepeatCount} {node.Timing.Fill} {node.Timing.NodeType}\n");
            foreach (TimeNode child in node.Timing.Children.Reverse())
            {
                open.Push(child);
            }
        }

        foreach (BuildEntry entry in timing.Builds)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{entry.GetType().Name} {entry.ShapeId} {entry.GroupId}\n");
        }

        return text.ToString();
    }

    private static byte[] BuildDeck()
    {
        using Presentation presentation = CreateDeck(out _, out _);

        // Every input is a whole deck that is read twice, so it is a small one.
        _ = presentation.Masters[0].Layouts.RemoveUnused();
        return Save(presentation);
    }

    private static Presentation CreateDeck(out AutoShape text, out AutoShape second)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        text = slide.Shapes.Shapes.AddTextBox(Box(100), "one two\nthree");
        second = slide.Shapes.Shapes.AddTextBox(Box(300), "four");
        return presentation;
    }

    // The templates of the catalog are what PowerPoint wrote into the decks of corpus/animation, so that the seeds are the markup of the corpus.
    private static List<ReadOnlyMemory<byte>> BuildSeeds()
    {
        (EffectPresetKey Key, EffectOptions? Options, bool ByParagraph)[] effects =
        [
            (new(EffectClass.Entrance, 10), null, true),
            (new(EffectClass.Entrance, 2, 8), new EffectOptions { TextIteration = new TextIteration(IterationUnit.Letter, false, Ratio.FromFraction(0.1)) }, false),
            (new(EffectClass.Entrance, 23, 16), null, false),
            (new(EffectClass.Emphasis, 8), new EffectOptions { AfterAnimation = AfterAnimation.HideAfterAnimation }, false),
            (new(EffectClass.Emphasis, 19), null, false),
            (new(EffectClass.Exit, 22, 4), null, false),
            (new(EffectClass.MotionPath, 1), null, false),
        ];
        var seeds = new List<ReadOnlyMemory<byte>> { Encoding.UTF8.GetBytes("<p:timing/>") };
        foreach ((EffectPresetKey key, EffectOptions? options, bool byParagraph) in effects)
        {
            using Presentation presentation = CreateDeck(out AutoShape text, out AutoShape second);
            SlideTiming timing = presentation.Slides[0].GetOrCreateTiming();
            AnimationEffect effect = timing.MainSequence.AddEffect(text, key, EffectTrigger.OnClick, options);
            if (byParagraph)
            {
                effect.TextBuild!.ShowByLevel();
            }

            if (key.PresetId == 10)
            {
                _ = timing.AddInteractiveSequence(text).AddEffect(second, key, EffectTrigger.OnClick);
            }

            // Longer inputs are cut by the engine, which would leave markup that is not well-formed.
            seeds.Add(Encoding.UTF8.GetBytes(TimingElement().Match(ReadSlide(Save(presentation))).Value));
        }

        return seeds;
    }

    private static Rect2D Box(double y)
    {
        return new Rect2D(Length.FromPoints(100), Length.FromPoints(y), Length.FromPoints(300), Length.FromPoints(100));
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static string ReadSlide(byte[] deck)
    {
        using var archive = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(PartName)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static byte[] Insert(ReadOnlySpan<byte> input)
    {
        string xml = ReadSlide(s_deck);
        var result = new MemoryStream();
        result.Write(s_deck);
        using (var archive = new ZipArchive(result, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(PartName)!.Delete();
            ZipArchiveEntry entry = archive.CreateEntry(PartName);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using Stream part = entry.Open();
            part.Write(Encoding.UTF8.GetBytes(xml.Replace(End, string.Empty, StringComparison.Ordinal)));
            part.Write(input);
            part.Write(Encoding.UTF8.GetBytes(End));
        }

        return result.ToArray();
    }

    [GeneratedRegex("<p:timing.*</p:timing>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TimingElement();
}
