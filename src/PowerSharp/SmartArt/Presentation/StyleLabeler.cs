// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.SmartArt;

/// <summary>Gives the instances of a build their style labels and numbers them (<c>presStyleLbl</c>, <c>presStyleIdx</c>, <c>presStyleCnt</c>, FR-SMA-140).</summary>
internal sealed class StyleLabeler(DataNavigator navigator)
{
    // The built-in labels of a level go up to the fourth.
    private const int LastLevel = 4;

    /// <summary>Labels the instances of a build.</summary>
    /// <param name="instances">The instances, a parent before its children and siblings in order, with their <c>presOf</c> links.</param>
    internal void Label(IReadOnlyList<PresentationInstance> instances)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (PresentationInstance instance in instances)
        {
            if (!instance.HasShape)
            {
                continue;
            }

            string label = string.IsNullOrEmpty(instance.LayoutNode.StyleLabel) ? DefaultFor(instance) : instance.LayoutNode.StyleLabel;
            int count = counts.GetValueOrDefault(label);
            if (!instance.Shape!.HideGeometry)
            {
                counts[label] = ++count;
            }

            // A hidden shape takes no number of its own: it has that of the visible one before it.
            instance.StyleLabel = label;
            instance.StyleIndex = Math.Max(0, count - 1);
        }

        foreach (PresentationInstance instance in instances)
        {
            instance.StyleCount = instance.StyleLabel is { } label ? counts.GetValueOrDefault(label) : 0;
        }
    }

    // The label of a layout node that declares none follows from the first point that it shows.
    private string DefaultFor(PresentationInstance instance)
    {
        SmartArtPoint shown = instance.PresentationOf.Count > 0 ? instance.PresentationOf[0] : instance.Context;
        return shown.Type switch
        {
            PointType.ParentTransition => Name("parChTrans2D", navigator.LevelOf(shown)),
            PointType.SiblingTransition => Name("sibTrans2D", navigator.LevelOf(shown)),
            PointType.Assistant => Name("asst", LevelOfManager(shown)),
            _ => Name("node", Math.Max(1, navigator.LevelOf(shown))),
        };

        static string Name(string label, int level)
        {
            return label + Math.Min(level, LastLevel).ToString(CultureInfo.InvariantCulture);
        }
    }

    // An assistant is labelled by the nearest node above it that is no assistant itself.
    private int LevelOfManager(SmartArtPoint assistant)
    {
        SmartArtPoint? above = navigator.ParentOf(assistant);
        while (above is { Type: PointType.Assistant })
        {
            above = navigator.ParentOf(above);
        }

        return above is null ? 0 : navigator.LevelOf(above);
    }
}
