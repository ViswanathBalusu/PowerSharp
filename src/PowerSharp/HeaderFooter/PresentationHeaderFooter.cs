// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>The presentation-wide header and footer settings, as the Apply to All button of PowerPoint's dialog sets them (spec 07 section 6.2 step 4, FR-DOM-128).</summary>
public sealed class PresentationHeaderFooter
{
    private readonly Presentation _presentation;

    internal PresentationHeaderFooter(Presentation presentation)
    {
        _presentation = presentation;
    }

    /// <summary>
    /// Applies the settings to every page of the scope and then sets the flags of the masters and layouts (or of the notes or handout master), so that new pages follow. It is one change of
    /// the presentation. Master and handout pages keep their placeholders: their visibility is their flags.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scope is not a member of <see cref="HeaderFooterScope"/>.</exception>
    /// <exception cref="ArgumentException">A text holds a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    /// <exception cref="InvalidOperationException">
    /// Header settings are given for the slides only, or an item cannot be shown or written on a page of the scope. Nothing has changed.
    /// </exception>
    public void Apply(HeaderFooterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ModelProperty.ThrowIfUndefined(settings.Scope, nameof(settings));
        Plan(settings, only: null).Run();
    }

    // Everything that can fail is checked here, so that an agent operation can validate with it; nothing changes before Run.
    internal HeaderFooterPlan Plan(HeaderFooterSettings settings, IReadOnlyList<Slide>? only)
    {
        bool slides = settings.Scope is HeaderFooterScope.Slides or HeaderFooterScope.All;
        bool notes = settings.Scope is HeaderFooterScope.Notes or HeaderFooterScope.All;
        bool handouts = settings.Scope is HeaderFooterScope.Handouts or HeaderFooterScope.All;
        var plan = new HeaderFooterPlan(settings);
        if (settings.Scope == HeaderFooterScope.Slides)
        {
            plan.ThrowIfHeader();
        }

        if (slides)
        {
            foreach (Slide slide in only ?? (IEnumerable<Slide>)_presentation.Slides)
            {
                if (!(settings.ExcludeTitleSlides && HeaderFooterPlan.IsTitle(slide.Layout)))
                {
                    plan.AddPage(slide);
                }
            }

            // A choice of slides changes those slides only; the defaults of new slides stay.
            foreach (SlideMaster master in only is null ? (IEnumerable<SlideMaster>)_presentation.Masters : [])
            {
                // The layouts first: their base is the effective value before the master changes.
                foreach (SlideLayout layout in master.Layouts)
                {
                    plan.AddFlags(layout, layout.HeaderFooter ?? master.HeaderFooter, header: false);
                }

                // PowerPoint's "Apply to All" writes the texts into the master too (TR-DOM-003).
                plan.AddTemplate(master, required: false);
                plan.AddFlags(master, master.HeaderFooter, header: false);
            }
        }

        if (notes)
        {
            foreach (Slide slide in only ?? (IEnumerable<Slide>)_presentation.Slides)
            {
                if (slide.Notes is { } page)
                {
                    plan.AddPage(page);
                }
            }

            if (_presentation.NotesMaster is { } notesMaster)
            {
                plan.AddTemplate(notesMaster, required: false);
                plan.AddFlags(notesMaster, notesMaster.HeaderFooter, header: true);
            }
        }

        if (handouts && _presentation.HandoutMaster is { } handout)
        {
            plan.AddTemplate(handout, required: true);
            plan.AddFlags(handout, handout.HeaderFooter, header: true);
        }

        return plan;
    }
}

// The pages and flags that one call changes. Everything that can fail is checked while they are collected, before the first mutation.
internal sealed class HeaderFooterPlan
{
    private static readonly HeaderFooterFlags s_off = new(SlideNumber: false, Header: false, Footer: false, DateTime: false);

    private readonly HeaderFooterSettings _settings;
    private readonly bool? _footer;
    private readonly bool? _slideNumber;
    private readonly bool? _dateTime;
    private readonly bool? _header;
    private readonly List<(SlideBase Page, bool Template)> _pages = [];
    private readonly List<(SlideBase Page, HeaderFooterFlags Flags)> _flags = [];

    internal HeaderFooterPlan(HeaderFooterSettings settings)
    {
        _settings = settings;
        _footer = settings.FooterVisible ?? (settings.FooterText is null ? null : true);
        _slideNumber = settings.SlideNumberVisible;
        _dateTime = settings.DateTimeVisible ?? (settings.DateTime is null ? null : true);
        _header = settings.HeaderVisible ?? (settings.HeaderText is null ? null : true);
        Validate(settings.FooterText);
        Validate(settings.HeaderText);
        Validate(settings.DateTime?.Text);
    }

    private bool IsEmpty => _footer is null && _slideNumber is null && _dateTime is null && _header is null;

    internal static bool IsTitle(SlideLayout? layout)
    {
        return layout?.LayoutType == SlideLayoutType.Title;
    }

    // FR-DOM-126: slides, slide masters and layouts have no header item.
    internal void ThrowIfHeader()
    {
        if (_settings.HeaderVisible is not null || _settings.HeaderText is not null)
        {
            throw new InvalidOperationException("Header items are supported on notes and handout pages only, not on slides.");
        }
    }

    // A slide or a notes slide: items are copied onto it and deleted from it.
    internal void AddPage(SlideBase page)
    {
        foreach ((PlaceholderType type, bool? visible, bool writes) in Items(page))
        {
            if (visible != true)
            {
                continue;
            }

            List<Shape> present = HeaderFooterItems.Find(page, type);
            Shape? target = present.Count > 0 ? present.Find(static s => s is ITextBodyOwner) ?? present[0] : null;
            if (target is null)
            {
                Shape source = HeaderFooterItems.FindSource(page, type, HeaderFooterSeams.Default)
                    ?? throw new InvalidOperationException(HeaderFooterItems.DescribeMissingSource(page, type, HeaderFooterSeams.Default));
                target = HeaderFooterSeams.Default.CreateCopy(source) is null
                    ? throw new InvalidOperationException(
                        "The " + HeaderFooterItems.DisplayName(type) + " placeholder offered to " + page.DiagnosticName + " cannot be copied onto a page.")
                    : source;
            }

            if (writes && target is not ITextBodyOwner)
            {
                throw new InvalidOperationException("The " + HeaderFooterItems.DisplayName(type) + " of " + page.DiagnosticName + " cannot hold text.");
            }
        }

        _pages.Add((page, false));
    }

    // A master, layout or handout page: only the content of the placeholders it has is written; its flags say what is visible.
    internal void AddTemplate(SlideBase page, bool required)
    {
        foreach ((PlaceholderType type, bool? visible, bool writes) in Items(page))
        {
            if (visible != true || !writes)
            {
                continue;
            }

            List<Shape> present = HeaderFooterItems.Find(page, type);
            if (present.Count == 0 ? required : !present.Exists(static s => s is ITextBodyOwner))
            {
                throw new InvalidOperationException(
                    page.DiagnosticName + " has no " + HeaderFooterItems.DisplayName(type) + " that can hold the text.");
            }
        }

        _pages.Add((page, true));
    }

    internal void AddFlags(SlideBase page, HeaderFooterFlags? current, bool header)
    {
        if (IsEmpty)
        {
            return;
        }

        if (_settings.ExcludeTitleSlides && page is SlideLayout layout && IsTitle(layout))
        {
            _flags.Add((page, s_off));
            return;
        }

        HeaderFooterFlags from = current ?? s_off;
        _flags.Add((page, new HeaderFooterFlags(
            _slideNumber ?? from.SlideNumber,
            header && (_header ?? from.Header),
            _footer ?? from.Footer,
            _dateTime ?? from.DateTime)));
    }

    internal void Run()
    {
        if (IsEmpty || (_pages.Count == 0 && _flags.Count == 0))
        {
            return;
        }

        using var batch = ChangeBatch.Begin(_pages.Count > 0 ? _pages[0].Page : _flags[0].Page);
        foreach ((SlideBase page, bool template) in _pages)
        {
            Write(page, template);
        }

        foreach ((SlideBase page, HeaderFooterFlags flags) in _flags)
        {
            switch (page)
            {
                case SlideLayout layout:
                    layout.HeaderFooter = flags;
                    break;
                case SlideMaster master:
                    master.HeaderFooter = flags;
                    break;
                case NotesMaster notes:
                    notes.HeaderFooter = flags;
                    break;
                case HandoutMaster handout:
                    handout.HeaderFooter = flags;
                    break;
                default:
                    break;
            }
        }
    }

    private static void Validate(string? text)
    {
        if (text is null)
        {
            return;
        }

        foreach (string line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', '\r'))
        {
            TextValidation.ThrowIfInvalidParagraphText(line, "settings");
        }
    }

    private IEnumerable<(PlaceholderType Type, bool? Visible, bool Writes)> Items(SlideBase page)
    {
        // The order in which PowerPoint adds the items (spec 07 section 6.2 step 2); it decides the shape order and IDs.
        yield return (PlaceholderType.DateTime, _dateTime, _settings.DateTime is not null);
        yield return (PlaceholderType.Footer, _footer, _settings.FooterText is not null);
        yield return (PlaceholderType.SlideNumber, _slideNumber, false);
        if (page is NotesSlide or NotesMaster or HandoutMaster)
        {
            yield return (PlaceholderType.Header, _header, _settings.HeaderText is not null);
        }
    }

    private void Write(SlideBase page, bool template)
    {
        SlideHeaderFooter view = template ? SlideHeaderFooter.OfTemplate(page) : new SlideHeaderFooter(page);
        foreach ((PlaceholderType type, bool? visible, bool writes) in Items(page))
        {
            if (visible is not { } shown || (template && (!shown || HeaderFooterItems.Find(page, type).Count == 0)))
            {
                continue;
            }

            if (!shown || !writes)
            {
                view.SetVisible(type, shown);
                continue;
            }

            switch (type)
            {
                case PlaceholderType.Footer:
                    view.FooterText = _settings.FooterText;
                    break;
                case PlaceholderType.Header:
                    view.HeaderText = _settings.HeaderText;
                    break;
                default:
                    view.DateTime = _settings.DateTime;
                    break;
            }
        }
    }
}
