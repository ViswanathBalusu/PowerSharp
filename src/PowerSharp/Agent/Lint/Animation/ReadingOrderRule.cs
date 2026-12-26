// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Animations;
using PowerSharp.Animation;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Animations;

/// <summary>
/// PSL2014 (spec 20 FR-ANI-954): the text shapes of a slide enter in another order than they are read, which is the order of the shape tree,
/// the reading order of PSL3811.
/// </summary>
internal static class ReadingOrderRule
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new Rule()]);

    private sealed class Rule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL2014", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Slide slide = context.Slide;
            var read = new Dictionary<uint, int>();
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (shape is AutoShape { TextBody: { } body, IsHidden: false } && body.Paragraphs.Any(static one => one.Text.Length > 0))
                {
                    read[shape.Id] = read.Count;
                }
            }

            // Each text shape with the effects from its first entrance to the next shape's, in sequence order.
            List<SlideEffect> main = [.. AnimationLintSupport.Effects(slide).Where(static one => one.Sequence is MainSequence)];
            List<(uint Shape, SlideEffect First)> entrances =
            [
                .. main.Where(one => one.Effect.Preset.Class == EffectClass.Entrance && one.Effect.Target is ShapeTarget { ShapeId: var id } && read.ContainsKey(id))
                    .GroupBy(static one => ((ShapeTarget)one.Effect.Target!).ShapeId)
                    .Select(static group => (group.Key, group.First())),
            ];
            List<(uint Shape, SlideEffect First)> wanted = [.. entrances.OrderBy(one => read[one.Shape])];
            if (entrances.Select(static one => one.Shape).SequenceEqual(wanted.Select(static one => one.Shape)))
            {
                return;
            }

            // Each move puts the next shape of the reading order at the next place that an entrance has now.
            List<uint> now = [.. main.Select(static one => one.Effect.Target is ShapeTarget { ShapeId: var id } ? id : 0)];
            var operations = new List<DeckOperation>();
            var order = main.Select(static one => one).ToList();
            var places = entrances.Select(static one => one.First.Index).ToList();
            for (int i = 0; i < wanted.Count; i++)
            {
                int from = order.FindIndex(one => ReferenceEquals(one, wanted[i].First));
                int to = places[i];
                if (from == to)
                {
                    continue;
                }

                operations.Add(new MoveAnimationOperation { Effect = AnimationRefSteps.Of(main[0].Sequence, slide.Timing!, from).ToString(), ToIndex = to });
                SlideEffect moved = order[from];
                order.RemoveAt(from);
                order.Insert(to, moved);
            }

            context.Report(ElementRef.Of(slide), "The text shapes enter in another order than they are read.", null, operations);
        }
    }
}
