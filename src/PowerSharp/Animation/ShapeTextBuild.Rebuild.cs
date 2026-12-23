// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Changing a text build (T20.12.02, T20.12.03, FR-ANI-191, FR-ANI-193 to FR-ANI-195). What PowerPoint makes of each change is in corpus/animation/presets/README.md.
public sealed partial class ShapeTextBuild
{
    // What each effect of a build animates, in order, and whether it starts by itself or with the one before it.
    internal static List<(ShapeSubTarget? Sub, bool IsHead)> Plan(AutoShape shape, TextBuildKind kind, int level, bool isReverse, bool hasBackground, bool isExit)
    {
        if (kind == TextBuildKind.AsOneObject)
        {
            return [(null, true)];
        }

        IReadOnlyList<Paragraph> paragraphs = shape.TextBody?.Paragraphs ?? [];
        var groups = new List<List<uint>>();
        bool isLedByBackground = hasBackground && !isExit;
        bool isFirstDeep = false;
        for (int i = 0; i < paragraphs.Count; i++)
        {
            if (AgentText.GetLength(paragraphs[i]) == 0)
            {
                continue;
            }

            bool isHead = kind == TextBuildKind.ByLevel && paragraphs[i].Level < level;
            if (groups.Count == 0 || isHead)
            {
                isFirstDeep |= groups.Count == 0 && !isHead;
                groups.Add([]);
            }

            groups[^1].Add((uint)i);
        }

        if (isReverse)
        {
            groups.Reverse();
            groups.ForEach(static group => group.Reverse());
        }

        // Deep paragraphs at the start have no paragraph to come with, only the background.
        bool isLedWith = isLedByBackground && isFirstDeep && (!isReverse || kind == TextBuildKind.AllParagraphsAtOnce);
        List<(ShapeSubTarget? Sub, bool IsHead)> plan = [.. groups.SelectMany((group, place) => group.Select((paragraph, index) => ((ShapeSubTarget?)new ParagraphRangeSubTarget(paragraph, paragraph), index == 0 && (place > 0 || !isLedWith))))];
        if (hasBackground)
        {
            plan.Insert(isExit ? plan.Count : 0, (new BackgroundSubTarget(), !isExit || kind != TextBuildKind.AllParagraphsAtOnce));
        }

        return plan;
    }

    private void Rebuild(TextBuildKind kind, int level, bool keepsEffects, Action? change)
    {
        AutoShape shape = Shape ?? throw new InvalidOperationException("The page has no shape " + Entry.ShapeId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        List<ParallelTimeNode> nodes = Nodes();
        SequenceTimeNode sequence = nodes.Count > 0 && new AnimationEffect(_timing, nodes[0]).SequenceNode() is { } found ? found : throw AnimationEffect.Removed();
        if (kind != TextBuildKind.AsOneObject && !TimingMaintenance.HasText(shape))
        {
            throw new InvalidOperationException("The shape has no text that could come in by paragraph.");
        }

        _timing.ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(_timing);
        bool wasAutomatic = Entry.AutoAdvance is not null;
        change?.Invoke();

        ParallelTimeNode first = nodes[0];
        bool hasBackground = !TimingMaintenance.IsForText(first) && TimingMaintenance.HasBackground(shape) && (Entry.AutoUpdateBackground != false || Entry.AnimateBackground == true);
        List<(ShapeSubTarget? Sub, bool IsHead)> plan = Plan(shape, kind, level, Reverse, hasBackground, first.Timing.PresetClass == EffectClass.Exit);
        if (kind == TextBuildKind.AsOneObject && !hasBackground && Entry.AutoUpdateBackground == false && !TimingMaintenance.IsForText(first) && TimingMaintenance.HasBackground(shape) && TimingMaintenance.HasText(shape))
        {
            plan = [(TextTargets.WholeText, true)];
        }

        var groups = new GroupBuilder(sequence);
        int place = groups.IndexOf(first);
        EffectTrigger trigger = groups.Entries[place].Trigger;
        TimingMaintenance.RemoveMark(first);

        // The copies come before the first effect gets its new target.
        var used = new HashSet<ParallelTimeNode>(ReferenceEqualityComparer.Instance);
        List<ParallelTimeNode> made = plan.ConvertAll(part =>
            keepsEffects && nodes.Find(node => (BehaviorTargets.Resolve(node) as ShapeTarget)?.Sub == part.Sub) is { } kept && used.Add(kept) ? kept
            : used.Add(first) ? first
            : TimingWriter.Copy(first));
        var entries = new List<GroupBuilder.Entry>();
        for (int i = 0; i < plan.Count; i++)
        {
            EffectNodes.SetTarget(made[i], Entry.ShapeId, new ShapeTarget(Entry.ShapeId, plan[i].Sub));
            if (Entry.AutoAdvance?.Milliseconds is { } pause)
            {
                EffectNodes.SetDelay(made[i], pause);
            }
            else if (wasAutomatic)
            {
                EffectNodes.SetDelay(made[i], 0);
            }

            entries.Add(new(made[i], !plan[i].IsHead ? EffectTrigger.WithPrevious
                : Entry.AutoAdvance is not null ? EffectTrigger.AfterPrevious
                : i > 0 || wasAutomatic ? EffectTrigger.OnClick
                : trigger));
        }

        // Effects of the group in another sequence are left where a file has them.
        var old = new HashSet<TimeNode>(nodes, ReferenceEqualityComparer.Instance);
        _ = groups.Entries.RemoveAll(entry => old.Contains(entry.Effect));
        groups.Entries.InsertRange(place, entries);
        groups.Apply();

        Entry.Build = kind switch
        {
            TextBuildKind.AllParagraphsAtOnce => ParagraphBuildKind.AllAtOnce,
            TextBuildKind.ByLevel => ParagraphBuildKind.Paragraph,
            _ => null,
        };
        if (kind == TextBuildKind.ByLevel)
        {
            Entry.Level = level > 1 ? (uint)level : null;
        }

        Entry.AnimateBackground = hasBackground ? true : null;
        if (kind == TextBuildKind.AsOneObject)
        {
            TimingMaintenance.MarkPlaceholder(first, shape);
        }
    }

    private void SetBackground(bool isAnimated)
    {
        ThrowIfCustom();
        List<ParallelTimeNode> nodes = Nodes();
        SequenceTimeNode sequence = nodes.Count > 0 && new AnimationEffect(_timing, nodes[0]).SequenceNode() is { } found ? found : throw AnimationEffect.Removed();
        if (isAnimated && (Shape is not { } shape || !TimingMaintenance.HasBackground(shape) || TimingMaintenance.IsForText(nodes[0])))
        {
            throw new InvalidOperationException("The shape has no fill and no line, or the effect changes the text only.");
        }

        _timing.ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(_timing);
        Entry.AnimateBackground = isAnimated ? true : null;
        Entry.AutoUpdateBackground = false;
        if (Kind == TextBuildKind.AsOneObject)
        {
            nodes.ForEach(node => EffectNodes.SetTarget(node, Entry.ShapeId, new ShapeTarget(Entry.ShapeId, isAnimated || Shape is not { } owner || !TimingMaintenance.HasText(owner) ? null : TextTargets.WholeText)));
            return;
        }

        var groups = new GroupBuilder(sequence);
        int first = groups.IndexOf(nodes[0]);
        EffectTrigger trigger = groups.Entries[first].Trigger;
        if (!isAnimated)
        {
            // The first paragraph starts as the background did.
            if (nodes.Find(static node => BehaviorTargets.Resolve(node) is ShapeTarget { Sub: BackgroundSubTarget }) is not { } background)
            {
                return;
            }

            groups.Entries.RemoveAt(groups.IndexOf(background));
            if (ReferenceEquals(background, nodes[0]) && nodes.Count > 1)
            {
                int next = groups.IndexOf(nodes[1]);
                groups.Entries[next] = groups.Entries[next] with { Trigger = trigger };
            }

            groups.Apply();
            return;
        }

        ParallelTimeNode added = TimingWriter.Copy(nodes[0]);
        EffectNodes.SetTarget(added, Entry.ShapeId, new ShapeTarget(Entry.ShapeId, new BackgroundSubTarget()));
        bool isAtOnce = Entry.Build == ParagraphBuildKind.AllAtOnce;
        if (nodes[0].Timing.PresetClass == EffectClass.Exit)
        {
            groups.Entries.Insert(groups.IndexOf(nodes[^1]) + 1, new(added, isAtOnce ? EffectTrigger.WithPrevious : Entry.AutoAdvance is null ? EffectTrigger.OnClick : EffectTrigger.AfterPrevious));
        }
        else
        {
            groups.Entries[first] = groups.Entries[first] with { Trigger = isAtOnce ? EffectTrigger.WithPrevious : Entry.AutoAdvance is null ? EffectTrigger.OnClick : EffectTrigger.AfterPrevious };
            groups.Entries.Insert(first, new(added, trigger));
        }

        groups.Apply();
    }
}
