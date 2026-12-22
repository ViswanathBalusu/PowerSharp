// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Adding effects (T20.11.02, FR-ANI-142, FR-ANI-143).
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
        return Insert(null, target, preset, trigger, options);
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
        return Insert(index, target, preset, trigger, options);
    }

    private AnimationEffect Insert(int? place, Shape target, EffectPresetKey key, EffectTrigger trigger, EffectOptions? options)
    {
        ArgumentNullException.ThrowIfNull(target);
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
        ParallelTimeNode effect = TemplateExpander.Expand(preset, key.Subtype, new ShapeTarget(target.Id), options ?? new EffectOptions());
        Timing.ThrowIfNotCanonical();

        using var batch = ChangeBatch.Begin(Timing);
        AddBuild(effect, target, preset.Template!.HasGroup);
        SequenceTimeNode node = GetOrAddNode();
        var groups = new GroupBuilder(node);
        groups.Entries.Insert(index, new GroupBuilder.Entry(effect, trigger));
        groups.Apply();
        return new AnimationEffect(Timing, effect);
    }

    // PowerPoint gives a group and a build to the effects of shapes that can have text, of charts and of SmartArt graphics, and not to those of pictures, connectors, groups and tables.
    private void AddBuild(ParallelTimeNode effect, Shape target, bool hasGroup)
    {
        Func<uint, uint, BuildEntry>? create = target switch
        {
            AutoShape shape when hasGroup => (id, group) => new ParagraphBuild(id, group) { AnimateBackground = HasBackground(shape) ? true : null },
            Charts.ChartFrame or SmartArt.SmartArtFrame => static (id, group) => new GraphicBuild(id, group),
            _ => null,
        };
        if (create is not null)
        {
            effect.Timing.GroupId = BuildListMaintenance.NextGroupId(Timing, target.Id);
            _ = BuildListMaintenance.GetOrAdd(Timing, target.Id, effect.Timing.GroupId.Value, create);
        }
    }

    // Whether the shape shows something without its text.
    private static bool HasBackground(AutoShape shape)
    {
        Formatting.EffectiveShapeFormat format = shape.GetEffectiveFormat();
        return format.Fill.Value is not Formatting.NoFill || format.Line.IsVisible;
    }
}
