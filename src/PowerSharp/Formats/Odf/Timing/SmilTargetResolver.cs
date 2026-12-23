// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Timing;

/// <summary>Finds what the timing of a slide refers to by ID, and derives the build list from the effects (FR-ODP-295, FR-ODP-298).</summary>
internal sealed class SmilTargetResolver
{
    private readonly OdfPartContext _part;
    private readonly Slide _slide;
    private readonly IReadOnlyCollection<string> _pageIds;

    /// <summary>Initializes the resolver for a slide. Its shapes have their IDs.</summary>
    /// <param name="part">The part, with the IDs of its shapes and paragraphs.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="pageIds">The <c>xml:id</c> and <c>draw:id</c> of the page.</param>
    public SmilTargetResolver(OdfPartContext part, Slide slide, IReadOnlyCollection<string> pageIds)
    {
        _part = part;
        _slide = slide;
        _pageIds = pageIds;
    }

    /// <summary>Gets whether an ID is the one of the page.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>Whether it is.</returns>
    public bool IsPage(string id)
    {
        return _pageIds.Contains(id);
    }

    /// <summary>Finds a shape of the slide.</summary>
    /// <param name="id">The ID.</param>
    /// <returns>The shape, or <see langword="null"/>.</returns>
    public Shape? FindShape(string id)
    {
        return _part.ShapeIds.TryResolve(id, out Shape shape) && shape.HasId && ReferenceEquals(shape.FindAncestor<SlideBase>(), _slide) ? shape : null;
    }

    /// <summary>Finds what a behavior animates.</summary>
    /// <param name="id">The <c>smil:targetElement</c>.</param>
    /// <param name="subItem">The <c>anim:sub-item</c>, or <see langword="null"/>.</param>
    /// <returns>The target, or <see langword="null"/> when the slide does not have it.</returns>
    public AnimationTarget? Resolve(string id, string? subItem)
    {
        id = id.Trim();
        if (FindShape(id) is { } shape)
        {
            return new ShapeTarget(shape.Id, subItem?.Trim() switch
            {
                "background" => new BackgroundSubTarget(),
                "text" => TextTargets.WholeText,
                _ => null,
            });
        }

        if (_part.ParagraphIds.TryResolve(id, out Paragraph paragraph) && paragraph.Parent is TextBody { Parent: Shape { HasId: true } owner } body && ReferenceEquals(owner.FindAncestor<SlideBase>(), _slide))
        {
            for (int i = 0; i < body.Paragraphs.Count; i++)
            {
                if (ReferenceEquals(body.Paragraphs[i], paragraph))
                {
                    return new ShapeTarget(owner.Id, new ParagraphRangeSubTarget((uint)i, (uint)i));
                }
            }
        }

        return IsPage(id) ? new SlideTarget() : null;
    }

    /// <summary>
    /// Gives the effects their groups and makes the build list that PowerPoint expects: an entry for each effect of a whole shape, and one for the effects of the same preset that
    /// bring in the parts of the text.
    /// </summary>
    /// <param name="timing">The timing of the slide.</param>
    public void DeriveBuilds(SlideTiming timing)
    {
        // The build that takes the next part of a shape, with the parts that it has.
        var open = new Dictionary<(uint Shape, EffectPresetKey Preset), (uint Group, HashSet<ShapeSubTarget> Parts)>();
        var effects = new Dictionary<ParagraphBuild, List<ParallelTimeNode>>(ReferenceEqualityComparer.Instance);
        foreach (ParallelTimeNode effect in EffectNodes.Of(timing).OfType<ParallelTimeNode>())
        {
            CommonTimeNode node = effect.Timing;
            if (node.PresetClass is not { } effectClass || BehaviorTargets.Resolve(effect) is not ShapeTarget target || _slide.Shapes.FindById(target.ShapeId) is not { } shape)
            {
                continue;
            }

            var preset = new EffectPresetKey(effectClass, node.PresetId ?? 0, node.PresetSubtype ?? 0);
            if (node.PresetId is { } id && EffectPresets.Find(effectClass, id) is { Template.HasGroup: false } && shape is AutoShape)
            {
                node.GroupId = null;
                continue;
            }

            ShapeSubTarget? part = target.Sub is ParagraphRangeSubTarget or BackgroundSubTarget ? target.Sub : null;
            uint group;
            if (node.GroupId is { } declared)
            {
                group = declared;
            }
            else if (part is not null && open.TryGetValue((target.ShapeId, preset), out (uint Group, HashSet<ShapeSubTarget> Parts) build) && build.Parts.Add(part))
            {
                group = build.Group;
            }
            else
            {
                group = BuildListMaintenance.NextGroupId(timing, target.ShapeId);
                if (part is not null)
                {
                    open[(target.ShapeId, preset)] = (group, [part]);
                }
            }

            node.GroupId = null;
            if (AnimationSequence.EntryOf(effect, shape, group) is not { } entry)
            {
                continue;
            }

            node.GroupId = group;
            BuildEntry used = BuildListMaintenance.GetOrAdd(timing, entry.ShapeId, entry.GroupId, (_, _) => entry);
            if (used is ParagraphBuild paragraphs)
            {
                if (!effects.TryGetValue(paragraphs, out List<ParallelTimeNode>? list))
                {
                    effects.Add(paragraphs, list = []);
                }

                list.Add(effect);
            }

            if (shape is AutoShape text && target.Sub is null)
            {
                TimingMaintenance.MarkPlaceholder(effect, text);
            }
        }

        foreach ((ParagraphBuild build, List<ParallelTimeNode> nodes) in effects)
        {
            SetKind(build, nodes);
        }
    }

    // By paragraph when more than the first part starts by itself, and to the level of the deepest paragraph that does.
    private void SetKind(ParagraphBuild build, List<ParallelTimeNode> effects)
    {
        List<(ShapeSubTarget? Sub, bool IsHead)> parts = effects.ConvertAll(static effect => (Sub: (BehaviorTargets.Resolve(effect) as ShapeTarget)?.Sub, IsHead: effect.Timing.NodeType != TimeNodeType.WithEffect));
        if (!parts.Exists(static part => part.Sub is ParagraphRangeSubTarget))
        {
            return;
        }

        build.AnimateBackground = parts.Exists(static part => part.Sub is BackgroundSubTarget or null) ? true : null;
        bool isAtOnce = parts.Count > 1 && parts.FindIndex(1, static part => part.IsHead) < 0;
        build.Build = isAtOnce ? ParagraphBuildKind.AllAtOnce : ParagraphBuildKind.Paragraph;
        if (isAtOnce || (_slide.Shapes.FindById(build.ShapeId) as AutoShape)?.TextBody?.Paragraphs is not { } paragraphs)
        {
            return;
        }

        int level = parts.Max(part => part is { IsHead: true, Sub: ParagraphRangeSubTarget range } && range.Start < paragraphs.Count ? paragraphs[(int)range.Start].Level + 1 : 1);
        build.Level = level > 1 ? (uint)level : null;
        uint[] order = [.. parts.Select(static part => part.Sub).OfType<ParagraphRangeSubTarget>().Select(static range => range.Start)];
        build.Reverse = order.Length > 1 && order.Zip(order.Skip(1)).All(static pair => pair.First > pair.Second) ? true : null;
    }
}
