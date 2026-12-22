// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Themes;

/// <summary>The options of <see cref="Presentation.ApplyTheme"/>.</summary>
public sealed record ApplyThemeOptions
{
    /// <summary>Gets the name of a color variant of the theme to apply to each target master (FR-THM-084), or <see langword="null"/> for none.</summary>
    public string? Variant { get; init; }

    /// <summary>Gets a value indicating whether the theme overrides of the pages that depend on the target masters are removed (FR-THM-164).</summary>
    public bool ClearOverrides { get; init; }
}

/// <summary>Applies a theme to masters (spec 08 section 6.6).</summary>
internal static class ThemeApplier
{
    internal static void Apply(Presentation presentation, Theme theme, IEnumerable<SlideBase>? masters, ApplyThemeOptions options)
    {
        var targets = new List<SlideBase>();
        var seen = new HashSet<SlideBase>(ReferenceEqualityComparer.Instance);
        foreach (SlideBase master in masters ?? presentation.Masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            if (master is not (SlideMaster or NotesMaster or HandoutMaster) || !ReferenceEquals(master.HomePresentation, presentation))
            {
                throw new ArgumentException("Only slide, notes and handout masters of this presentation can get a theme.", nameof(masters));
            }

            if (seen.Add(master))
            {
                targets.Add(master);
            }
        }

        Theme source = theme.Clone();
        if (options.Variant is { } name && source.ExtraColorSchemes.FindByName(name) is null)
        {
            throw new ArgumentException("The theme has no color variant of that name.", nameof(options));
        }

        // The pictures come in before the first change, so that a failure leaves the masters as they were.
        ThemeRelationshipTargets.AttachTheme(presentation, source);
        using var mutation = MutationScope.Begin(presentation.VersionStamp);
        presentation.VersionStamp.BeginBatch();
        try
        {
            foreach (SlideBase master in targets)
            {
                Theme applied = Assign(master, source);
                if (options.Variant is { } variant)
                {
                    applied.ApplyColorVariant(applied.ExtraColorSchemes.FindByName(variant)!);
                }

                if (options.ClearOverrides)
                {
                    ClearOverrides(presentation, master);
                }
            }
        }
        finally
        {
            presentation.VersionStamp.EndBatch(presentation, changed: false);
        }
    }

    private static Theme Assign(SlideBase master, Theme theme)
    {
        switch (master)
        {
            case SlideMaster slideMaster:
                slideMaster.Theme = theme;
                return slideMaster.Theme;
            case NotesMaster notesMaster:
                notesMaster.Theme = theme;
                return notesMaster.Theme;
            default:
                var handout = (HandoutMaster)master;
                handout.Theme = theme;
                return handout.Theme;
        }
    }

    private static void ClearOverrides(Presentation presentation, SlideBase master)
    {
        if (master is SlideMaster slideMaster)
        {
            foreach (SlideLayout layout in slideMaster.Layouts)
            {
                layout.ThemeOverride = null;
            }

            foreach (Slide slide in presentation.Slides)
            {
                if (ReferenceEquals(slide.Layout?.Master, slideMaster) || (slide.Layout is null && presentation.Masters.Count == 1))
                {
                    slide.ThemeOverride = null;
                }
            }
        }
        else if (master is NotesMaster)
        {
            foreach (Slide slide in presentation.Slides)
            {
                if (slide.Notes is { } notes)
                {
                    notes.ThemeOverride = null;
                }
            }
        }
    }
}
