// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>
/// The states of every preset that PowerPoint made, at five moments of every click step (T20.03.01, TR-ANI-007). The files in Golden have been reviewed; when a test fails and the new states are right, take the
/// file of the output folder that the message names.
/// </summary>
[TestClass]
public sealed class EndToEndStateTests
{
    [TestMethod]
    [DataRow("entrance")]
    [DataRow("exit")]
    [DataRow("emphasis")]
    [DataRow("paths")]
    public void States_EqualTheGoldenFile(string deck)
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-" + deck);
        var actual = new StringBuilder();
        foreach (Slide slide in presentation.Slides)
        {
            if (slide.Timing is { MainSequence.Effects.Count: > 0 } timing)
            {
                Write(actual, slide, timing);
            }
        }

        string folder = Path.Combine(AppContext.BaseDirectory, "Golden");
        string golden = Path.Combine(folder, deck + ".state.txt");
        string[] expected = File.Exists(golden) ? File.ReadAllLines(golden) : [];
        string[] lines = actual.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        int different = Enumerable.Range(0, Math.Max(expected.Length, lines.Length)).FirstOrDefault(i => i >= expected.Length || i >= lines.Length || expected[i] != lines[i], -1);
        if (different >= 0)
        {
            _ = Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, deck + ".actual.txt");
            File.WriteAllText(file, actual.ToString());
            Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"Line {different + 1} is '{lines.ElementAtOrDefault(different)}' and not '{expected.ElementAtOrDefault(different)}'. All states: {file}"));
        }
    }

    private static void Write(StringBuilder text, Slide slide, SlideTiming timing)
    {
        AnimationEffect effect = timing.MainSequence.Effects[0];
        var timeline = SlideTimeline.Compile(slide);
        _ = text.Append(CultureInfo.InvariantCulture, $"# {slide.Name}: {effect.Preset.Class} {effect.Preset.PresetId}.{effect.Preset.Subtype}\n");
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            // An effect that repeats until the next click is looked at in its first ten seconds.
            double duration = timeline.GetStepDuration(step).Milliseconds ?? 10_000;
            foreach (double part in duration == 0 ? new double[] { 0 } : [0, 0.25, 0.5, 0.75, 1])
            {
                SlideAnimationState state = timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(duration * part)));
                _ = text.Append(CultureInfo.InvariantCulture, $"{step} {duration * part:0.###}:");
                foreach ((uint id, TargetAnimationState shape) in state.Shapes.OrderBy(static pair => pair.Key))
                {
                    _ = text.Append(CultureInfo.InvariantCulture, $" [{id}{Describe(shape)}]");
                }

                _ = text.Append('\n');
            }
        }
    }

    private static string Describe(TargetAnimationState shape)
    {
        var text = new StringBuilder(Look(shape));
        if (shape.Background is { IsStatic: false } background)
        {
            _ = text.Append(" {background").Append(Look(background)).Append('}');
        }

        foreach (TextRangeState range in shape.TextRanges.Where(static range => !range.IsStatic))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {{{range.Start}+{range.Length}{Look(range)}}}");
        }

        return text.ToString();
    }

    private static string Hex(Rgba32? color)
    {
        return color is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value.R:X2}{value.G:X2}{value.B:X2}{value.A:X2}") : string.Empty;
    }

    private static string Look(AnimatedState state)
    {
        if (!state.IsVisible)
        {
            return " hidden";
        }

        List<string> parts = [];
        Add(state.Offset != SlidePoint.Zero, $"at {state.Offset.X:0.####},{state.Offset.Y:0.####}");
        Add(state.ScaleX != 1 || state.ScaleY != 1, $"scale {state.ScaleX:0.####},{state.ScaleY:0.####}");
        Add(state.Rotation != Angle.Zero, $"turn {state.Rotation.Degrees:0.###}");
        Add(state.Opacity != 1, $"opacity {state.Opacity:0.####}");
        Add(state.Colors?.Fill is not null, $"fill {Hex(state.Colors?.Fill)}");
        Add(state.Colors?.Line is not null, $"line {Hex(state.Colors?.Line)}");
        Add(state.Colors?.Text is not null, $"text {Hex(state.Colors?.Text)}");
        Add(state.Colors?.Dim is not null, $"dim {Hex(state.Colors?.Dim)}");
        Add(state.Filter is not null, $"{state.Filter?.Kind}({state.Filter?.Parameter}) {(state.Filter?.IsOut == true ? "out" : "in")} {state.Filter?.Progress:0.####}");
        foreach ((string name, AnimatedValue value) in state.OtherAttributes.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            Add(true, $"{name}={value.Text}{value.Number:0.####}{Hex(value.Color)}");
        }

        return parts.Count == 0 ? " as declared" : " " + string.Join(", ", parts);

        void Add(bool shown, FormattableString part)
        {
            if (shown)
            {
                parts.Add(FormattableString.Invariant(part));
            }
        }
    }
}
