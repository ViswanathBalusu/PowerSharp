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

    /// <summary>Notes that shapes with their drawings came from another page, or stayed on one that has another layout now.</summary>
    /// <param name="shape">A shape on the page where it is now.</param>
    /// <param name="old">The theme fonts that the shape had, from <see cref="FontsOf(SlideBase)"/>.</param>
    /// <param name="page">The page where it is now.</param>
    internal static void OnMoved(Shape shape, FontScheme? old, SlideBase page)
    {
        if (Holds(shape) && !AreSame(old, FontsOf(page)))
        {
            MarkStale([shape]);
        }
    }

    /// <summary>Notes that the copy of a layout is on its master.</summary>
    /// <param name="source">The layout that was copied.</param>
    /// <param name="copy">The copy.</param>
    internal static void OnCopied(SlideLayout source, SlideLayout copy)
    {
        foreach (Shape shape in copy.Shapes.Shapes)
        {
            OnMoved(shape, FontsOf(source), copy);
        }
    }

    /// <summary>Gets the theme fonts that a page shows its shapes with, or <see langword="null"/> when it has no master yet, which means those of a new theme.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The fonts, which are part of the model.</returns>
    internal static FontScheme? FontsOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.ThemeOverride?.Fonts ?? FontsOf(slide.Layout),
            SlideLayout layout => FontsOf(layout),
            SlideMaster master => master.ThemeOrNull?.Fonts,
            NotesSlide notes => notes.ThemeOverride?.Fonts ?? notes.HomePresentation.NotesMaster?.ThemeOrNull?.Fonts,
            NotesMaster notesMaster => notesMaster.ThemeOrNull?.Fonts,
            HandoutMaster handout => handout.ThemeOrNull?.Fonts,
            _ => null,
        };
    }

    /// <summary>Whether a shape is a diagram or has one inside it.</summary>
    /// <param name="shape">The shape.</param>
    internal static bool Holds(Shape shape)
    {
        return shape is SmartArtFrame || (shape is GroupShape group && group.Shapes.Any(Holds));
    }

    /// <summary>Gets the theme fonts of a layout as a slide uses them.</summary>
    /// <param name="layout">The layout, or <see langword="null"/>.</param>
    internal static FontScheme? FontsOf(SlideLayout? layout)
    {
        return layout?.ThemeOverride?.Fonts ?? layout?.Master?.ThemeOrNull?.Fonts;
    }

    private static bool AreSame(FontScheme? first, FontScheme? second)
    {
        if (ReferenceEquals(first, second))
        {
            return true;
        }

        first ??= new Theme().Fonts;
        second ??= new Theme().Fonts;
        return AreSame(first.Major, second.Major) && AreSame(first.Minor, second.Minor);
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
