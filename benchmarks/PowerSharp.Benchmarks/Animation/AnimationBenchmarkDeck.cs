// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Animation;

/// <summary>The slide that the budgets of animations are about (NFR-ANI-001 to 004).</summary>
public static class AnimationBenchmarkDeck
{
    private static readonly string[] s_effects = ["flyIn", "bounce", "swivel", "bounce", "fade"];

    /// <summary>Makes a deck with one slide of 50 boxes and effects on them, the first on a click and the four after it with it or after it.</summary>
    /// <param name="effects">The number of effects; 200 in the budgets, which gives about 2,000 time nodes.</param>
    /// <returns>The deck.</returns>
    public static Presentation Create(int effects)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var boxes = new List<AutoShape>();
        for (int i = 0; i < 50; i++)
        {
            boxes.Add(slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20 + (i % 10 * 60)), Length.FromPoints(20 + (i / 10 * 80)), Length.FromPoints(50), Length.FromPoints(60)), "Box"));
        }

        for (int i = 0; i < effects; i++)
        {
            EffectPresetKey key = EffectPresets.FindByName(s_effects[i % s_effects.Length], EffectClass.Entrance)!.Key;
            EffectTrigger trigger = (i % 5) switch { 0 => EffectTrigger.OnClick, 3 => EffectTrigger.AfterPrevious, _ => EffectTrigger.WithPrevious };
            _ = slide.GetOrCreateTiming().MainSequence.AddEffect(boxes[i % boxes.Count], key, trigger);
        }

        return presentation;
    }

    /// <summary>Saves a deck.</summary>
    /// <param name="presentation">The deck.</param>
    /// <returns>The file.</returns>
    public static byte[] Save(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    /// <summary>Counts the time nodes of the timing of the first slide.</summary>
    /// <param name="presentation">The deck.</param>
    /// <returns>The number.</returns>
    public static int CountNodes(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return Count(presentation.Slides[0].GetOrCreateTiming().Root);
    }

    private static int Count(TimeNode node)
    {
        return 1 + node.Timing.Children.Sum(Count);
    }
}
