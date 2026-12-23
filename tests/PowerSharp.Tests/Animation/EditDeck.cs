// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing.Corpus;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// The deck <c>team-authored/animations-edits</c>, in which PowerPoint made one edit of the animation pane on each second slide (corpus/animation/presets/README.md). The names of the slides say
/// which: <c>before 1: c w a</c> has a click, a with and an after effect, and <c>after 1: trigger 2 a</c> is the slide with the trigger of the second one changed.
/// </summary>
internal static class EditDeck
{
    // The deck takes seconds to load. An edit changes the first slide of its own pair only, so that the comparisons share one copy, one after another.
    private static readonly Lazy<Presentation> s_edited = new(Load);

    /// <summary>Loads the deck.</summary>
    public static Presentation Load()
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(static candidate => candidate.Id == "team-authored/animations-edits");
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/animations-edits is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return AnimationDeck.Load(file.ReadAllBytes());
    }

    /// <summary>Makes edits as PowerPoint made them, and compares the markup.</summary>
    /// <param name="command">The first word of the edits.</param>
    /// <param name="atLeast">How many edits there are.</param>
    /// <param name="isInteractive">Whether the effects are in an interactive sequence.</param>
    public static void Compare(string command, int atLeast, bool isInteractive = false)
    {
        lock (s_edited)
        {
            Compare(s_edited.Value, command, atLeast, isInteractive);
        }
    }

    /// <summary>Gets what differs in the markup of two timings, apart from the IDs of the nodes.</summary>
    public static string Difference(SlideTiming? expected, SlideTiming? actual)
    {
        return Difference(Write(expected), actual);
    }

    /// <summary>Gets what differs in the markup of a timing from markup that <see cref="Write"/> gave.</summary>
    public static string Difference(XElement? expected, SlideTiming? actual)
    {
        XElement? written = Write(actual);
        if (expected is not { } left || written is not { } right)
        {
            return ReferenceEquals(expected, written) ? string.Empty : "only one has a timing";
        }

        var differences = new List<string>();
        TimingFixtures.Differ(left, right, string.Empty, differences);
        return string.Join(" | ", differences);
    }

    private static void Compare(Presentation presentation, string command, int atLeast, bool isInteractive)
    {
        var problems = new List<string>();
        int count = 0;
        for (int i = 0; i + 1 < presentation.Slides.Count; i++)
        {
            Slide before = presentation.Slides[i];
            Slide after = presentation.Slides[i + 1];
            if (before.Name?.StartsWith("before", StringComparison.Ordinal) != true || before.Name.EndsWith("interactive", StringComparison.Ordinal) != isInteractive)
            {
                continue;
            }

            string effects = Text(before);
            string edit = Text(after);

            // PowerPoint left the group of the first effect the delay of its old place here, and starts it there: after "w a c", "move 1 3".
            if (edit.Split(' ')[0] != command || (effects, edit) == ("w a c", "move 1 3"))
            {
                continue;
            }

            count++;
            AnimationSequence sequence = isInteractive ? before.Timing!.InteractiveSequences[0] : before.Timing!.MainSequence;
            foreach (string step in edit.Split(", "))
            {
                Edit(before, sequence, step.Split(' '));
            }

            if (Difference(after.Timing, before.Timing) is { Length: > 0 } difference)
            {
                problems.Add(effects + " | " + edit + ": " + difference);
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        Assert.IsGreaterThanOrEqualTo(atLeast, count);
    }

    private static void Edit(Slide slide, AnimationSequence sequence, string[] step)
    {
        int number = int.Parse(step[1], CultureInfo.InvariantCulture);
        AnimationEffect? effect = step[0] is "add" or "insert" ? null : sequence.Effects[number - 1];
        double value = step.Length > 2 && double.TryParse(step[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;
        switch (step[0])
        {
            case "add":
            case "insert":
                string[] token = step[2].Split('@');
                Shape shape = slide.Shapes.Shapes[token.Length > 1 ? int.Parse(token[1], CultureInfo.InvariantCulture) - 1 : sequence is InteractiveSequence ? 2 : sequence.Effects.Count];

                // The object model of PowerPoint takes the number of the last effect for the end.
                int place = number >= sequence.Effects.Count ? sequence.Effects.Count : number - 1;
                EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
                _ = step[0] == "add" ? sequence.AddEffect(shape, fade, Trigger(token[0])) : sequence.InsertEffect(place, shape, fade, Trigger(token[0]));
                break;
            case "remove":
                sequence.RemoveEffect(effect!);
                break;
            case "move":
                sequence.MoveEffect(effect!, (int)value - 1);
                break;
            case "trigger":
                effect!.Trigger = Trigger(step[2]);
                break;
            case "triggershape":
                effect!.MoveTo(slide.Timing!.AddInteractiveSequence(slide.Shapes.Shapes[(int)value - 1]), 0);
                break;
            case "duration":
                effect!.Timing.Duration = TimeSpan.FromSeconds(value);
                break;
            case "delay":
                effect!.Timing.Delay = TimeSpan.FromSeconds(value);
                break;
            case "repeat":
                effect!.Timing.Repeat = EffectRepeat.Count(value);
                break;
            case "repeatfor":
                effect!.Timing.Repeat = EffectRepeat.For(TimeSpan.FromSeconds(value));
                break;
            case "reverse":
                effect!.Timing.AutoReverse = true;
                break;
            case "rewind":
                effect!.Timing.Rewind = true;
                break;
            case "restart":
                effect!.Timing.Restart = value switch { 1 => TimeNodeRestart.Always, 2 => TimeNodeRestart.WhenNotActive, _ => TimeNodeRestart.Never };
                break;
            case "speed":
                effect!.Timing.Speed = Primitives.Ratio.FromFraction(value);
                break;
            case "accelerate":
                effect!.Timing.Accelerate = Primitives.Ratio.FromFraction(value);
                break;
            case "decelerate":
                effect!.Timing.Decelerate = Primitives.Ratio.FromFraction(value);
                break;
            default:
                Assert.Fail("No test makes the edit " + step[0]);
                break;
        }
    }

    private static EffectTrigger Trigger(string token)
    {
        return token switch
        {
            "c" => EffectTrigger.OnClick,
            "w" => EffectTrigger.WithPrevious,
            "a" => EffectTrigger.AfterPrevious,
            _ => throw new ArgumentException(token, nameof(token)),
        };
    }

    private static string Text(Slide slide)
    {
        return slide.Name![(slide.Name!.IndexOf(": ", StringComparison.Ordinal) + 2)..];
    }

    /// <summary>Writes a timing. The IDs become places in the document, so that those of the same nodes are the same, and the default of <c>restart</c>, which PowerPoint writes when it is set, is left out.</summary>
    public static XElement? Write(SlideTiming? timing)
    {
        if (timing is null || TimingFixtures.Forgotten(timing) is not { } element)
        {
            return null;
        }

        XElement[] nodes = [.. element.Descendants(TimingXml.CommonNode)];
        var places = nodes.Select(static (node, place) => (Id: node.Attribute("id")?.Value, Place: place)).Where(static pair => pair.Id is not null).ToDictionary(static pair => pair.Id!, static pair => pair.Place, StringComparer.Ordinal);
        foreach (XElement reference in element.Descendants(TimingXml.P + "tn"))
        {
            reference.SetAttributeValue("val", places[reference.Attribute("val")!.Value]);
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            // The nodes that end an effect or play its sound have none.
            nodes[i].SetAttributeValue("id", nodes[i].Attribute("id") is null ? null : i);
            if (nodes[i].Attribute("restart")?.Value == "always")
            {
                nodes[i].SetAttributeValue("restart", null);
            }
        }

        return element;
    }
}
