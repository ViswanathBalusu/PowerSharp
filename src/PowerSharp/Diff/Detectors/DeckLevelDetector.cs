// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Themes;

namespace PowerSharp.Diffing;

/// <summary>Compares sections (names and members), themes (colors, fonts, effects) and document properties of two decks.</summary>
internal sealed class DeckLevelDetector : IChangeDetector<Presentation>
{
    public void Detect(Presentation before, Presentation after, DiffOptions options, ICollection<DiffChange> changes)
    {
        if ((options.Scopes & DiffScopes.Slides) != 0)
        {
            Sections(before, after, options, changes);
        }

        if ((options.Scopes & DiffScopes.Theme) != 0)
        {
            Themes(before, after, options, changes);
        }

        if ((options.Scopes & DiffScopes.Properties) != 0)
        {
            Properties(before, after, options, changes);
        }
    }

    private static void Sections(Presentation before, Presentation after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var old = before.Sections.ToDictionary(static section => section.Id);
        foreach (Section now in after.Sections)
        {
            if (!old.Remove(now.Id, out Section? was))
            {
                changes.Add(DiffChange.Added(DiffElementKind.Section, ElementRef.Of(now), ChangeSink.Quote(now.Name)));
                continue;
            }

            var sink = new ChangeSink(changes, DiffElementKind.Section, ElementRef.Of(was), ElementRef.Of(now));
            sink.Content("name", was.Name, now.Name, options);
            sink.Text("slides", Members(was), Members(now));
        }

        foreach (Section gone in old.Values.OrderBy(static section => section.RefNumber))
        {
            changes.Add(DiffChange.Removed(DiffElementKind.Section, ElementRef.Of(gone), ChangeSink.Quote(gone.Name)));
        }
    }

    private static string Members(Section section)
    {
        return string.Join(',', section.Slides.Select(static slide => ElementRef.Of(slide).ToString()));
    }

    private static void Themes(Presentation before, Presentation after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var sink = new ChangeSink(changes, DiffElementKind.Theme, ElementRef.Deck, ElementRef.Deck);
        for (int i = 0; i < Math.Min(before.Masters.Count, after.Masters.Count); i++)
        {
            Theme was = before.Masters[i].Theme;
            Theme now = after.Masters[i].Theme;
            string prefix = string.Create(CultureInfo.InvariantCulture, $"themes[{i}].");
            sink.Content(prefix + "name", was.Name, now.Name, options);
            foreach (ThemeColorSlot slot in Enum.GetValues<ThemeColorSlot>())
            {
                sink.Text(prefix + "colors." + slot, was.Colors[slot].ToString(), now.Colors[slot].ToString());
            }

            Fonts(sink, prefix + "fonts.major", was.Fonts.Major, now.Fonts.Major);
            Fonts(sink, prefix + "fonts.minor", was.Fonts.Minor, now.Fonts.Minor);
            sink.Add(!was.Formats.EffectStyles.SequenceEqual(now.Formats.EffectStyles), prefix + "effects", was.Formats.Name, now.Formats.Name);
        }
    }

    private static void Fonts(ChangeSink sink, string path, ThemeFontCollection was, ThemeFontCollection now)
    {
        sink.Text(path + ".latin", was.Latin.Typeface, now.Latin.Typeface);
        sink.Text(path + ".eastAsian", was.EastAsian.Typeface, now.EastAsian.Typeface);
        sink.Text(path + ".complexScript", was.ComplexScript.Typeface, now.ComplexScript.Typeface);
    }

    private static void Properties(Presentation before, Presentation after, DiffOptions options, ICollection<DiffChange> changes)
    {
        var sink = new ChangeSink(changes, DiffElementKind.Properties, ElementRef.Deck, ElementRef.Deck);
        CoreProperties was = before.Properties.Core;
        CoreProperties now = after.Properties.Core;
        sink.Content("title", was.Title, now.Title, options);
        sink.Content("subject", was.Subject, now.Subject, options);
        sink.Content("creator", was.Creator, now.Creator, options);
        sink.Content("keywords", was.Keywords, now.Keywords, options);
        sink.Content("description", was.Description, now.Description, options);
        sink.Content("category", was.Category, now.Category, options);
        sink.Content("contentStatus", was.ContentStatus, now.ContentStatus, options);
        sink.Content("language", was.Language, now.Language, options);
    }
}
