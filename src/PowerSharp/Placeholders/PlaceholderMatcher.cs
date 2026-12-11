// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The type classes of spec 07 section 6.1: placeholder types that stand for each other when a placeholder looks for its parent.
/// </summary>
internal enum PlaceholderTypeClass
{
    /// <summary>The title class: <see cref="PlaceholderType.Title"/> and <see cref="PlaceholderType.CenteredTitle"/>.</summary>
    Title,

    /// <summary>
    /// The body class: <see cref="PlaceholderType.Body"/>, <see cref="PlaceholderType.Subtitle"/>, <see cref="PlaceholderType.Object"/>,
    /// <see cref="PlaceholderType.Chart"/>, <see cref="PlaceholderType.Table"/>, <see cref="PlaceholderType.ClipArt"/>,
    /// <see cref="PlaceholderType.Diagram"/>, <see cref="PlaceholderType.Media"/>, <see cref="PlaceholderType.Picture"/> and
    /// <see cref="PlaceholderType.Unknown"/>.
    /// </summary>
    Body,

    /// <summary>The singleton class of <see cref="PlaceholderType.DateTime"/>.</summary>
    DateTime,

    /// <summary>The singleton class of <see cref="PlaceholderType.Footer"/>.</summary>
    Footer,

    /// <summary>The singleton class of <see cref="PlaceholderType.SlideNumber"/>.</summary>
    SlideNumber,

    /// <summary>The singleton class of <see cref="PlaceholderType.Header"/>.</summary>
    Header,

    /// <summary>The singleton class of <see cref="PlaceholderType.SlideImage"/>.</summary>
    SlideImage,
}

/// <summary>
/// Finds the parent of a placeholder on the page it is based on (spec 07 section 6.1, FR-DOM-101 to FR-DOM-104, FR-DOM-110): the
/// placeholder of a slide on its layout, the placeholder of a layout on its master and the placeholder of a notes slide on the
/// notes master.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Match"/> is the rule itself: a pure function of the shape and the page to search, which reads the model and nothing
/// else, so the same model gives the same parent in the same order (deterministic output). The page decides which rules apply: a
/// layout is searched with the slide rules (index, then the type fallback of the title and singleton classes), a master with the
/// layout rules (the type class) and a notes master with the notes rule (the same type). <see cref="Bind"/> finds the page of the
/// shape's own page and caches the result per (shape, presentation version) in the effective-value cache (FR-DOM-105, FR-ARC-031),
/// so any change of the model, in the shape, in a layout or in a master, makes the next read match again.
/// </para>
/// <para>
/// Placeholders at any depth of the shape tree take part, in paint order (FR-SHP-004): a placeholder inside a group of a layout
/// is a candidate like a top-level one. Grouping a placeholder is refused in the editing API (FR-SHP-202), so only files of other
/// producers hold such placeholders.
/// </para>
/// <para>
/// Matching reports <c>PS0710</c> (info) to the editing diagnostics of the presentation when a placeholder is bound by the type
/// fallback or finds no parent although there is a page to search; the key de-duplicates repeats per placeholder. A placeholder
/// that declares that it has no layout counterpart (index 4294967295) and a page without a counterpart page report nothing:
/// the former is deliberate, and the latter is a repair that has its own code. Explaining a binding reports nothing.
/// </para>
/// </remarks>
internal static class PlaceholderMatcher
{
    private static readonly EffectiveGroup<Shape, PlaceholderBinding> s_binding = new(
        "placeholderBinding",
        static shape => Match(shape, FindCounterpart(shape), shape.Presentation?.EditDiagnostics));

    /// <summary>Returns the type class of a placeholder type (spec 07 section 6.1).</summary>
    /// <param name="type">The type.</param>
    /// <returns>The class; a type that is not a member counts as the body class, like <see cref="PlaceholderType.Unknown"/>.</returns>
    internal static PlaceholderTypeClass ClassOf(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.Title or PlaceholderType.CenteredTitle => PlaceholderTypeClass.Title,
            PlaceholderType.DateTime => PlaceholderTypeClass.DateTime,
            PlaceholderType.Footer => PlaceholderTypeClass.Footer,
            PlaceholderType.SlideNumber => PlaceholderTypeClass.SlideNumber,
            PlaceholderType.Header => PlaceholderTypeClass.Header,
            PlaceholderType.SlideImage => PlaceholderTypeClass.SlideImage,
            _ => PlaceholderTypeClass.Body,
        };
    }

    /// <summary>
    /// Returns the binding of <paramref name="shape"/> to its parent on the page that its own page is based on, from the
    /// effective-value cache when it was computed for the current version of the presentation; otherwise matches and
    /// reports <c>PS0710</c> where the rules require it.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The binding; equal to what <see cref="Match"/> returns for <see cref="FindCounterpart"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static PlaceholderBinding Bind(Shape shape)
    {
        return s_binding.Get(shape);
    }

    /// <summary>
    /// Returns the page that the placeholders of the page of <paramref name="shape"/> are matched against: the master of a layout
    /// and the notes master of a notes slide.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>
    /// The layout, master or notes master; <see langword="null"/> for a shape that is not attached to a page, for the shapes of
    /// masters (which have no parent) and for pages whose counterpart does not exist. A slide has no layout binding yet: it is
    /// added with the slide factory (T07.09.01), which makes this return the slide's layout.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static SlideBase? FindCounterpart(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.FindAncestor<SlideBase>() switch
        {
            SlideLayout layout => layout.Master,
            NotesSlide notes => notes.HomePresentation.NotesMaster,
            _ => null,
        };
    }

    /// <summary>
    /// Finds the parent of <paramref name="shape"/> on <paramref name="counterpart"/> with the rules of spec 07 section 6.1.
    /// </summary>
    /// <param name="shape">The shape; one that is not a placeholder has no parent.</param>
    /// <param name="counterpart">
    /// The page to search: the layout of a slide placeholder, the master of a layout placeholder or the notes master of a notes
    /// placeholder; <see langword="null"/> when there is none, which gives no parent and reports nothing.
    /// </param>
    /// <param name="reporter">Receives <c>PS0710</c> for a type fallback and for a placeholder without a parent; <see langword="null"/> reports nothing.</param>
    /// <returns>The binding with the rule, the parent and the candidates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="counterpart"/> is a slide, a notes slide or a handout master, which no placeholder is based on.</exception>
    internal static PlaceholderBinding Match(Shape shape, SlideBase? counterpart, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (counterpart is not null && counterpart.Kind is not (PageKind.Layout or PageKind.Master or PageKind.NotesMaster))
        {
            throw new ArgumentException(
                "Placeholders are matched against a layout, a master or a notes master, not against " + counterpart.DiagnosticName + ".",
                nameof(counterpart));
        }

        if (shape.Placeholder is not { } marker || counterpart is null)
        {
            return new PlaceholderBinding(shape, PlaceholderBindingRule.None, null, []);
        }

        PlaceholderBinding binding = counterpart.Kind switch
        {
            PageKind.Layout => MatchOnLayout(shape, marker, counterpart),
            PageKind.Master => MatchOnMaster(shape, marker, counterpart),
            _ => MatchOnNotesMaster(shape, marker, counterpart),
        };

        // A slide placeholder that declares no layout counterpart is the file's own statement; every other None and every fallback is a repair.
        bool declaredWithoutParent = counterpart.Kind == PageKind.Layout && marker.EffectiveIndex == Placeholder.NoLayoutCounterpart;
        if (binding.Rule == PlaceholderBindingRule.TypeFallback || (binding.Rule == PlaceholderBindingRule.None && !declaredWithoutParent))
        {
            ReportUnmatched(shape, binding.Rule, reporter);
        }

        return binding;
    }

    // A slide placeholder on its layout (steps 1 to 4 of section 6.1, FR-DOM-102).
    private static PlaceholderBinding MatchOnLayout(Shape shape, Placeholder marker, SlideBase layout)
    {
        uint index = marker.EffectiveIndex;
        if (index == Placeholder.NoLayoutCounterpart)
        {
            return new PlaceholderBinding(shape, PlaceholderBindingRule.None, layout, []);
        }

        List<Shape>? found = null;
        foreach (Shape candidate in layout.Shapes.Descendants())
        {
            if (candidate.Placeholder is { } other && other.EffectiveIndex == index)
            {
                (found ??= []).Add(candidate);
            }
        }

        if (found is not null)
        {
            return new PlaceholderBinding(shape, PlaceholderBindingRule.Index, layout, found.ToArray());
        }

        // The title class and the singletons stand for themselves on a layout; the body class has no fallback, because its
        // members cannot be told apart without the index.
        PlaceholderTypeClass typeClass = ClassOf(marker.Type);
        if (typeClass != PlaceholderTypeClass.Body)
        {
            foreach (Shape candidate in layout.Shapes.Descendants())
            {
                if (candidate.Placeholder is { } other && ClassOf(other.Type) == typeClass)
                {
                    (found ??= []).Add(candidate);
                }
            }
        }

        return found is null
            ? new PlaceholderBinding(shape, PlaceholderBindingRule.None, layout, [])
            : new PlaceholderBinding(shape, PlaceholderBindingRule.TypeFallback, layout, found.ToArray());
    }

    // A layout placeholder on its master, by the type class (FR-DOM-103). The master has no header and no slide image.
    private static PlaceholderBinding MatchOnMaster(Shape shape, Placeholder marker, SlideBase master)
    {
        PlaceholderType? wanted = ClassOf(marker.Type) switch
        {
            PlaceholderTypeClass.Title => PlaceholderType.Title,
            PlaceholderTypeClass.Body => PlaceholderType.Body,
            PlaceholderTypeClass.DateTime => PlaceholderType.DateTime,
            PlaceholderTypeClass.Footer => PlaceholderType.Footer,
            PlaceholderTypeClass.SlideNumber => PlaceholderType.SlideNumber,
            _ => null,
        };

        Shape[] found = wanted is { } type ? FindByType(master, type) : [];
        return new PlaceholderBinding(shape, found.Length > 0 ? PlaceholderBindingRule.TypeClass : PlaceholderBindingRule.None, master, found);
    }

    // A notes-slide placeholder on the notes master, by its type (FR-DOM-104). A type that is not in the schema has no counterpart there:
    // it binds by index only (FR-DOM-111), and the notes master rule has no index step.
    private static PlaceholderBinding MatchOnNotesMaster(Shape shape, Placeholder marker, SlideBase notesMaster)
    {
        Shape[] found = marker.Type == PlaceholderType.Unknown ? [] : FindByType(notesMaster, marker.Type);
        return new PlaceholderBinding(shape, found.Length > 0 ? PlaceholderBindingRule.Type : PlaceholderBindingRule.None, notesMaster, found);
    }

    private static Shape[] FindByType(SlideBase page, PlaceholderType type)
    {
        List<Shape>? found = null;
        foreach (Shape candidate in page.Shapes.Descendants())
        {
            if (candidate.Placeholder is { } other && other.Type == type)
            {
                (found ??= []).Add(candidate);
            }
        }

        return found is null ? [] : found.ToArray();
    }

    private static void ReportUnmatched(Shape shape, PlaceholderBindingRule rule, DiagnosticsReporter? reporter)
    {
        if (reporter is null || !reporter.IsEnabled(DiagnosticDescriptors.PlaceholderUnmatched))
        {
            return;
        }

        string? elementRef = HyperlinkQuery.FormatRef(shape);
        string kind = rule == PlaceholderBindingRule.TypeFallback ? "typeFallback" : "noParent";
        reporter.Report(
            DiagnosticDescriptors.PlaceholderUnmatched,
            deduplicationKey: elementRef is null ? null : "placeholderUnmatched:" + kind + ":" + elementRef,
            elementRef: elementRef);
    }
}
