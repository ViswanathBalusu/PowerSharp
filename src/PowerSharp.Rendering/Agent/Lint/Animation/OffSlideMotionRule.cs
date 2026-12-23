// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL2011 (spec 20 section 12.4): a motion path or an animated scale takes more than 10 percent of a shape outside the slide, beyond what
/// is outside at rest, at a state that the timeline engine evaluates. Entrances that fly in have neither and are left alone.
/// </summary>
internal sealed class OffSlideMotionRule : ILintRule
{
    private const int SamplesPerSecond = 10;
    private const double MaxSeconds = 10;

    public LintRuleDescriptor Descriptor { get; } = new("PSL2011", LintRuleTarget.Slide,
        [new LintThreshold("maxOutsidePercent", 10, 0, 100, "The share of a shape, in percent, that may leave the slide.")]);

    public void Check(LintContext context)
    {
        Slide slide = context.Slide;
        if (slide.Timing is not { } timing)
        {
            return;
        }

        IReadOnlyList<AnimationEffect> main = timing.MainSequence.Effects;
        var moved = new HashSet<uint>();
        foreach (AnimationSequence sequence in timing.InteractiveSequences.Prepend<AnimationSequence>(timing.MainSequence))
        {
            foreach (AnimationEffect effect in sequence.Effects)
            {
                if (effect.Target is ShapeTarget { ShapeId: var id } && effect.Behaviors.Any(static one => one is AnimateMotionBehavior or AnimateScaleBehavior))
                {
                    _ = moved.Add(id);
                }
            }
        }

        if (moved.Count == 0)
        {
            return;
        }

        var timeline = SlideTimeline.Compile(slide);
        SlideSize size = context.Presentation.SlideSize;
        double allowed = context.GetThreshold("maxOutsidePercent") / 100;
        var outside = new SortedDictionary<uint, double>();
        for (int step = 0; step <= timeline.ClickCount; step++)
        {
            double seconds = Math.Min(timeline.GetStepDuration(step).Time?.TotalSeconds ?? MaxSeconds, MaxSeconds);
            int count = (int)Math.Ceiling(seconds * SamplesPerSecond);
            for (int sample = 0; sample <= count; sample++)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                SlideAnimationState state = timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromSeconds(Math.Min(seconds, (double)sample / SamplesPerSecond))));
                foreach (uint id in moved)
                {
                    if (slide.Shapes.FindById(id) is not { } shape || !state.Shapes.TryGetValue(id, out TargetAnimationState? now) || !now.IsVisible)
                    {
                        continue;
                    }

                    (double x, double y, double w, double h) = Fractions(shape, size);
                    double share = Outside(x + now.Offset.X + (w * (1 - now.ScaleX) / 2), y + now.Offset.Y + (h * (1 - now.ScaleY) / 2), w * now.ScaleX, h * now.ScaleY)
                        - Outside(x, y, w, h);
                    if (share > allowed + 1e-6 && share > outside.GetValueOrDefault(id))
                    {
                        outside[id] = share;
                    }
                }
            }
        }

        foreach ((uint id, double share) in outside)
        {
            Shape shape = slide.Shapes.FindById(id)!;
            var operations = new List<DeckOperation>();
            for (int i = 0; i < main.Count; i++)
            {
                if (main[i].Target is ShapeTarget { ShapeId: var target } && target == id
                    && main[i].Behaviors.OfType<AnimateMotionBehavior>().FirstOrDefault()?.Path is { } path
                    && Fitted(path, Fractions(shape, size), allowed) is { } fitted)
                {
                    operations.Add(new SetMotionPathOperation { Effect = AnimationRefSteps.Of(timing.MainSequence, timing, i).ToString(), Path = fitted });
                }
            }

            context.Report(ElementRef.Of(shape), "{outsidePercent}% of the shape leaves the slide.", [new LintValue("outsidePercent", Math.Round(share * 100))], operations);
        }
    }

    private static (double X, double Y, double Width, double Height) Fractions(Shape shape, SlideSize size)
    {
        Rect2D bounds = shape.GetSlideBounds();
        return ((double)bounds.X.Emu / size.Width.Emu, (double)bounds.Y.Emu / size.Height.Emu, (double)bounds.Width.Emu / size.Width.Emu, (double)bounds.Height.Emu / size.Height.Emu);
    }

    private static double Outside(double x, double y, double width, double height)
    {
        if (width <= 0 || height <= 0)
        {
            return 0;
        }

        double inside = Math.Max(0, Math.Min(1, x + width) - Math.Max(0, x)) * Math.Max(0, Math.Min(1, y + height) - Math.Max(0, y));
        return 1 - (inside / (width * height));
    }

    /// <summary>The path drawn smaller about its start, so that each of its points keeps the shape on the slide.</summary>
    private static JsonElement? Fitted(MotionPath path, (double X, double Y, double Width, double Height) shape, double allowed)
    {
        double scale = 1;
        SlidePoint[] points = [.. path.Segments.SelectMany(static one => one.Points.ToArray())];
        if (points.Length == 0)
        {
            return null;
        }

        // Half of what is allowed on each axis keeps the two axes together within it.
        double atX = allowed / 2 * shape.Width;
        double atY = allowed / 2 * shape.Height;
        foreach (SlidePoint point in points)
        {
            double x = point.X - points[0].X;
            double y = point.Y - points[0].Y;
            if (x != 0)
            {
                double room = x > 0 ? 1 - shape.X - shape.Width + atX : shape.X + atX;
                scale = Math.Min(scale, Math.Max(0, room) / Math.Abs(x));
            }

            if (y != 0)
            {
                double room = y > 0 ? 1 - shape.Y - shape.Height + atY : shape.Y + atY;
                scale = Math.Min(scale, Math.Max(0, room) / Math.Abs(y));
            }
        }

        using var buffer = new System.IO.MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("segments");
            foreach (MotionPathSegment segment in path.Segments)
            {
                writer.WriteStartObject();
                writer.WriteString("cmd", segment.Command switch { MotionPathCommand.MoveTo => "M", MotionPathCommand.LineTo => "L", MotionPathCommand.CurveTo => "C", _ => "Z" });
                writer.WriteStartArray("points");
                foreach (SlidePoint point in segment.Points)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("x", Math.Round(points[0].X + ((point.X - points[0].X) * scale), 5, MidpointRounding.ToZero));
                    writer.WriteNumber("y", Math.Round(points[0].Y + ((point.Y - points[0].Y) * scale), 5, MidpointRounding.ToZero));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return JsonElement.Parse(buffer.ToArray());
    }
}
