// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>
/// Makes the drawings stale whose texts are measured with a theme font that changed (spec 18 section 6.9). The theme types call it from the edits of their
/// fonts; a page that takes its fonts from elsewhere keeps its drawings.
/// </summary>
internal static class SmartArtThemeFonts
{
    /// <summary>Notes that the fonts of a theme or of a theme override changed.</summary>
    /// <param name="changed">The page whose theme or override it is, or a node inside of it.</param>
    internal static void OnChanged(ModelNode changed)
    {
        // A node that a reader builds is part of no page yet.
        if (changed.Presentation is not { } presentation || (changed as SlideBase ?? changed.FindAncestor<SlideBase>()) is not { } source)
        {
            return;
        }

        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
        {
            if (Uses(page, source, presentation))
            {
                MarkStale(page.Shapes.Shapes);
            }
        }
    }

    /// <summary>Notes that a font scheme took the place of another one, when the two have different fonts.</summary>
    /// <param name="page">The page whose theme or override it is, or a node inside of it.</param>
    /// <param name="old">The scheme that was used before, or <see langword="null"/> for the inherited one.</param>
    /// <param name="current">The scheme that is used now, or <see langword="null"/> for the inherited one.</param>
    internal static void OnReplaced(ModelNode page, FontScheme? old, FontScheme? current)
    {
        if (old is null || current is null ? !ReferenceEquals(old, current) : !(AreSame(old.Major, current.Major) && AreSame(old.Minor, current.Minor)))
        {
            OnChanged(page);
        }
    }

    private static bool AreSame(ThemeFontCollection first, ThemeFontCollection second)
    {
        return first.Latin == second.Latin && first.EastAsian == second.EastAsian && first.ComplexScript == second.ComplexScript && first.Scripts.SequenceEqual(second.Scripts);
    }

    // Whether the fonts of a page come from the theme or the override of the source.
    private static bool Uses(SlideBase page, SlideBase source, Presentation presentation)
    {
        if (ReferenceEquals(page, source))
        {
            return true;
        }

        return page switch
        {
            Slide { ThemeOverride: null or { Fonts: null }, Layout: { } layout } =>
                ReferenceEquals(layout, source) || (layout.ThemeOverride?.Fonts is null && ReferenceEquals(layout.Master, source)),
            SlideLayout { ThemeOverride: null or { Fonts: null } } layout => ReferenceEquals(layout.Master, source),
            NotesSlide { ThemeOverride: null or { Fonts: null } } => ReferenceEquals(presentation.NotesMaster, source),
            _ => false,
        };
    }

    private static void MarkStale(IEnumerable<Shape> shapes)
    {
        var pending = new Stack<IEnumerable<Shape>>();
        pending.Push(shapes);
        while (pending.TryPop(out IEnumerable<Shape>? level))
        {
            foreach (Shape shape in level)
            {
                if (shape is SmartArtFrame frame)
                {
                    frame.Diagram.MarkStale(SmartArtStaleReason.ThemeFonts);
                }
                else if (shape is GroupShape group)
                {
                    pending.Push(group.Shapes);
                }
            }
        }
    }
}
