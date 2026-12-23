// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Adding effects (T20.11.02, FR-ANI-142, FR-ANI-143).
#pragma warning disable RS0026 // The overloads of spec 20 section 3.6 differ in the type of the first arguments; the options are optional in each.
public abstract partial class AnimationSequence
{
    /// <summary>Adds an effect at the end.</summary>
    /// <param name="target">The shape that it animates.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The shape is on another page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect AddEffect(Shape target, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        return Insert(null, target, null, preset, trigger, options);
    }

    /// <summary>Adds an effect at a place. The effects behind it keep their triggers, so that one that starts with or after its predecessor now follows the new effect.</summary>
    /// <param name="index">The place in <see cref="Effects"/>.</param>
    /// <param name="target">The shape that it animates.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The shape is on another page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The place is not in the sequence.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect InsertEffect(int index, Shape target, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        return Insert(index, target, null, preset, trigger, options);
    }

    // The most effects that one call makes. PowerPoint has to show each in the animation pane.
    private const int MaxParts = 10_000;

    private AnimationEffect Insert(int? place, Shape target, ShapeSubTarget? part, EffectPresetKey key, EffectTrigger trigger, EffectOptions? options)
    {
        ArgumentNullException.ThrowIfNull(target);
        return Insert(place, target, [(part, true)], (id, effect) => EntryOf(effect, target, id), key, trigger, options)[0];
    }

    // Adds an effect for each part of a graphic; they share a group. The first has the trigger, and each other step starts on a click.
    private List<AnimationEffect> InsertParts(Shape target, List<(ShapeSubTarget Sub, bool IsHead)> parts, Func<uint, BuildEntry> build, EffectPresetKey key, EffectTrigger trigger, EffectOptions? options)
    {
        return Insert(null, target, parts.ConvertAll(static part => ((ShapeSubTarget?)part.Sub, part.IsHead)), (id, _) => build(id), key, trigger, options);
    }

    private List<AnimationEffect> Insert(int? place, Shape target, List<(ShapeSubTarget? Sub, bool IsHead)> parts, Func<uint, ParallelTimeNode, BuildEntry?> build, EffectPresetKey key, EffectTrigger trigger, EffectOptions? options)
    {
        ModelProperty.ThrowIfUndefined(trigger, nameof(trigger));
        if (!IsOnPage(target))
        {
            throw new ArgumentException("The shape is not on the page of the timing.", nameof(target));
        }

        int count = Effects.Count;
        int index = place ?? count;
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, count);
        EffectPreset preset = EffectPresets.Find(key.Class, key.PresetId)
            ?? throw new ArgumentException("The catalog has no preset " + key.PresetId.ToString(CultureInfo.InvariantCulture) + " of the class " + key.Class + ".", nameof(key));
        List<ParallelTimeNode> effects = parts.ConvertAll(part => TemplateExpander.Expand(preset, key.Subtype, new ShapeTarget(target.Id, part.Sub), options ?? new EffectOptions()));
        Timing.ThrowIfNotCanonical();

        using var batch = ChangeBatch.Begin(Timing);
        uint group = BuildListMaintenance.NextGroupId(Timing, target.Id);
        if ((preset.Template!.HasGroup || target is not AutoShape) && build(group, effects[0]) is { } entry)
        {
            if (entry.Parent is null)
            {
                _ = BuildListMaintenance.GetOrAdd(Timing, entry.ShapeId, entry.GroupId, (_, _) => entry);
            }

            effects.ForEach(effect => effect.Timing.GroupId = entry.GroupId);
        }

        var groups = new GroupBuilder(GetOrAddNode());
        for (int i = 0; i < effects.Count; i++)
        {
            groups.Entries.Insert(index + i, new GroupBuilder.Entry(effects[i], i == 0 ? trigger : parts[i].IsHead ? EffectTrigger.OnClick : EffectTrigger.WithPrevious));
        }

        groups.Apply();
        foreach (ParallelTimeNode effect in effects)
        {
            // Both name the effect by its ID, which it has in the timing only.
            options?.AfterAnimation?.Write(effect);
            EffectSound.Write(effect, options?.Sound);
        }

        if (target is AutoShape shape && parts[0].Sub is null && effects[0].Timing.GroupId is not null)
        {
            TimingMaintenance.MarkPlaceholder(effects[0], shape);
        }

        return effects.ConvertAll(effect => new AnimationEffect(Timing, effect));
    }

    // PowerPoint gives a group and a build to the effects of shapes that can have text, of charts and of SmartArt graphics, and not to those of pictures, connectors, groups and tables.
    internal static BuildEntry? EntryOf(ParallelTimeNode effect, Shape target, uint group)
    {
        return target switch
        {
            AutoShape shape => new ParagraphBuild(shape.Id, group)
            {
                // The object model of PowerPoint leaves the kind out for one paragraph, and then PowerPoint animates the whole text when it opens its own file.
                Build = BehaviorTargets.Resolve(effect) is ShapeTarget { Sub: ParagraphRangeSubTarget } ? ParagraphBuildKind.Paragraph : null,
                AnimateBackground = !TimingMaintenance.IsForText(effect) && TimingMaintenance.HasBackground(shape) ? true : null,
            },
            Charts.ChartFrame or SmartArt.SmartArtFrame => new GraphicBuild(target.Id, group),

            // Seen for the verbs of a chart of Microsoft Graph, which is an old OLE chart.
            PowerSharp.Objects.OleObjectFrame ole when effect.Timing.PresetClass == EffectClass.OleVerb && ole.ProgId?.StartsWith("MSGraph.Chart", StringComparison.OrdinalIgnoreCase) == true => new OleChartBuild(target.Id, group),
            _ => null,
        };
    }

    // The last build of a graphic that a new part can join.
    private GraphicBuild? FindBuild(Shape graphic, EffectClass effectClass, ShapeSubTarget part, Func<GraphicBuild, bool> isSame)
    {
        return (Timing.BuildsOrNull ?? Enumerable.Empty<BuildEntry>()).OfType<GraphicBuild>().LastOrDefault(build => graphic.HasId && build.ShapeId == graphic.Id && isSame(build)
            && EffectNodes.OfGroup(Timing, build.ShapeId, build.GroupId) is { Count: > 0 } effects
            && effects.TrueForAll(effect => effect.Timing.PresetClass == effectClass && (BehaviorTargets.Resolve(effect) as ShapeTarget)?.Sub != part));
    }

    private static void ThrowIfPartsAreWrong(int count, string parameter)
    {
        if (count is 0 or > MaxParts)
        {
            throw new ArgumentException(count == 0 ? "The graphic has no parts that could be animated." : "The graphic has more than " + MaxParts.ToString(CultureInfo.InvariantCulture) + " parts. Animate it as one object.", parameter);
        }
    }
}
