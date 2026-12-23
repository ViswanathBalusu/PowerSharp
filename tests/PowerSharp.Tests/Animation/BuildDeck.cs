// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// The deck <c>team-authored/animations-builds</c>, in which each slide has the name of what PowerPoint did with its animation (corpus/animation/presets/README.md). A test takes the timing away, does the same
/// again and compares the markup.
/// </summary>
internal static class BuildDeck
{
    private static readonly Lazy<Presentation> s_deck = new(static () => Load("team-authored/animations-builds"));

    public static Presentation Load(string id)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == id);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck " + id + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return AnimationDeck.Load(file.ReadAllBytes());
    }

    /// <summary>Does again what was done on some slides.</summary>
    /// <param name="atLeast">How many slides there are.</param>
    /// <param name="choose">Gets the words of the name of a slide and returns what to do with it, or <see langword="null"/>. No two tests take the same slide, for they share the deck.</param>
    /// <param name="adjust">Changes the markup of the deck to what PowerSharp writes on purpose.</param>
    public static void Compare(int atLeast, Func<string[], Action<Slide, EffectPresetKey>?> choose, Action<XElement>? adjust = null)
    {
        lock (s_deck)
        {
            var problems = new List<string>();
            int count = 0;
            foreach (Slide slide in s_deck.Value.Slides)
            {
                if (slide.Timing is not { } timing || timing.MainSequence.Effects.Count == 0)
                {
                    continue;
                }

                if (choose(slide.Name!.Split(' ')) is not { } edit)
                {
                    continue;
                }

                XElement expected = EditDeck.Write(timing)!;
                adjust?.Invoke(expected);
                EffectPresetKey preset = timing.MainSequence.Effects[0].Preset;
                timing.MainSequence.Clear();
                edit(slide, preset);
                count++;
                if (EditDeck.Difference(expected, slide.Timing) is { Length: > 0 } difference)
                {
                    problems.Add(slide.Name + ": " + difference);
                }
            }

            if (problems.Count > 0)
            {
                Assert.Fail(string.Join("\n", problems));
            }

            Assert.IsGreaterThanOrEqualTo(atLeast, count);
        }
    }

    /// <summary>The rectangle or the text box of a slide.</summary>
    public static AutoShape Shape(Slide slide, uint id = 2)
    {
        return (AutoShape)slide.Shapes.FindById(id)!;
    }

    /// <summary>Changes a build to one of the object model: 0 as one object, 1 all at once, and 2 to 6 by the first to the fifth level.</summary>
    public static void Show(AnimationEffect effect, int kind)
    {
        ShapeTextBuild build = effect.TextBuild!;
        switch (kind)
        {
            case 0:
                build.ShowAsOneObject();
                break;
            case 1:
                build.ShowAllParagraphsAtOnce();
                break;
            default:
                build.ShowByLevel(kind - 1);
                break;
        }
    }

    public static AnimationEffect Add(Slide slide, uint shape, int kind, EffectTrigger trigger = EffectTrigger.OnClick, EffectPresetKey? preset = null, EffectOptions? options = null)
    {
        AnimationEffect effect = slide.Timing!.MainSequence.AddEffect(Shape(slide, shape), preset ?? EffectPresets.Resolve(EffectType.Fade), trigger, options);
        if (kind != 0)
        {
            Show(effect, kind);
        }

        return effect;
    }

    public static EffectTrigger Trigger(string number)
    {
        return number switch { "1" => EffectTrigger.OnClick, "2" => EffectTrigger.WithPrevious, _ => EffectTrigger.AfterPrevious };
    }

    public static int Number(string word)
    {
        return int.Parse(word, CultureInfo.InvariantCulture);
    }
}
