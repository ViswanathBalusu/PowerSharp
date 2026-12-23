// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Settings;

/// <summary>
/// Reads <c>presentation:settings</c> into the slide-show settings and the custom shows (FR-ODP-327, FR-ODP-328), and keeps the forms, scripts and event
/// listeners of the document (FR-ODP-329).
/// </summary>
/// <remarks>
/// <para>
/// A show that starts again after a pause (<c>presentation:endless</c> with a <c>presentation:pause</c> longer than zero) is a kiosk show with that restart
/// interval, which is what the writer makes of one; without a pause it is a loop. LibreOffice writes the pause <c>P0D</c> for every loop. A
/// <c>presentation:start-page</c> is a range from that slide to the last one. The attributes without an equivalent (mouse visibility and pen, stay on top,
/// end-slide display, transition on click) are preserved with <see cref="Presentation.SlideShow"/>.
/// </para>
/// <para>
/// <c>presentation:pages</c> separates page names with commas and has no way to write a name with a comma, so a name that is not known is tried together
/// with the names after it.
/// </para>
/// </remarks>
internal sealed class PresentationSettingsReader
{
    private const int MaxNameParts = 8;

    private readonly OdfPartContext _part;
    private readonly Presentation _presentation;
    private readonly List<(string Name, string Pages, DiagnosticLocation? Location)> _shows = [];
    private string? _startPage;
    private string? _showName;
    private DiagnosticLocation? _location;

    /// <summary>Initializes the reader.</summary>
    /// <param name="part">The context of <c>content.xml</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public PresentationSettingsReader(OdfPartContext part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _part = part;
        _presentation = part.Document.Presentation;
    }

    /// <summary>Reads a child of <c>office:presentation</c>, <c>office:body</c> or the root element that belongs to the whole document.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for an element that is neither the settings nor the forms, scripts or event listeners of the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public bool TryRead(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Presentation, "settings"))
        {
            ReadSettings(reader);
            return true;
        }

        if (OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Office && reader.LocalName is "forms" or "scripts" or "event-listeners")
        {
            _part.Capture.CaptureElement(reader, _presentation.Settings, PreservedAnchor.PartLevel);
            return true;
        }

        return false;
    }

    /// <summary>Applies what names pages: the custom shows, the start page and the show that runs.</summary>
    /// <param name="findSlide">Finds a slide by the name of its page.</param>
    /// <exception cref="ArgumentNullException"><paramref name="findSlide"/> is <see langword="null"/>.</exception>
    public void Complete(Func<string, Slide?> findSlide)
    {
        ArgumentNullException.ThrowIfNull(findSlide);
        foreach ((string name, string pages, DiagnosticLocation? location) in _shows)
        {
            if (_part.Scope.Budget.Check(LimitIds.MaxCustomShows, _presentation.CustomShows.Count + 1L, location) == LimitDecision.Clamp)
            {
                break;
            }

            _ = _presentation.CustomShows.AddLoaded(UniqueName(name), null, FindSlides(pages, findSlide, location));
        }

        if (_showName is not null)
        {
            if (_presentation.CustomShows.FindByName(_showName) is { } show)
            {
                _presentation.SlideShow.Range = SlideShowRange.FromCustomShow(show);
            }
            else
            {
                ReportUnknown("show", _showName, _location);
            }
        }
        else if (_startPage is not null)
        {
            if (findSlide(_startPage) is { } first)
            {
                if (first.Index > 0)
                {
                    _presentation.SlideShow.Range = SlideShowRange.FromSlides(first.Index + 1, _presentation.Slides.Count);
                }
            }
            else
            {
                ReportUnknown("page", _startPage, _location);
            }
        }

        _shows.Clear();
        _showName = null;
        _startPage = null;
    }

    private void ReadSettings(XmlReader reader)
    {
        _location = _part.Locate(reader);
        SlideShowSettings show = _presentation.SlideShow;
        _startPage = NotEmpty(reader, "start-page");
        _showName = NotEmpty(reader, "show");
        bool? endless = ReadFlag(reader, "endless");
        if (OdfDuration.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "pause"), _part.Scope, "presentation:pause", _location, out TimeSpan pause)
            && pause > TimeSpan.Zero && endless == true)
        {
            show.Mode = SlideShowMode.Kiosk;
            show.KioskRestart = pause <= SlideShowSettings.MaxKioskRestart ? pause : SlideShowSettings.MaxKioskRestart;
        }

        if (endless is not null)
        {
            show.Loop = endless;
        }

        if (ReadFlag(reader, "full-screen") == false)
        {
            show.Mode = SlideShowMode.Browsed;
        }

        if (ReadFlag(reader, "force-manual") is { } manual)
        {
            show.UseTimings = !manual;
        }

        switch (OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "animations")?.Trim())
        {
            case null:
                break;
            case "enabled":
                show.ShowAnimation = true;
                break;
            case "disabled":
                show.ShowAnimation = false;
                break;
            default:
                OdfValueSupport.ReportInvalid(_part.Scope, "presentation:animations", _location);
                break;
        }

        _ = _part.Capture.CaptureAttributes(reader, show, static r =>
            OdfNamespaces.Identify(r.NamespaceURI) == OdfNamespace.Presentation
            && r.LocalName is "start-page" or "show" or "endless" or "pause" or "full-screen" or "force-manual" or "animations");
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            if (OdfNamespaces.IsElement(child, OdfNamespace.Presentation, "show") && NotEmpty(child, "name") is { } name)
            {
                _shows.Add((name, OdfNamespaces.GetAttribute(child, OdfNamespace.Presentation, "pages") ?? string.Empty, _part.Locate(child)));
                child.Skip();
            }
            else
            {
                _part.Capture.CaptureElement(child, show, PreservedAnchor.PartLevel);
            }
        });
    }

    private static string? NotEmpty(XmlReader reader, string localName)
    {
        return OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, localName) is { Length: > 0 } value ? value : null;
    }

    private bool? ReadFlag(XmlReader reader, string localName)
    {
        return OdfBoolean.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, localName), _part.Scope, "presentation:" + localName, _location, out bool value)
            ? value
            : null;
    }

    private List<Slide> FindSlides(string pages, Func<string, Slide?> findSlide, DiagnosticLocation? location)
    {
        var slides = new List<Slide>();
        if (pages.Length == 0)
        {
            return slides;
        }

        string[] names = pages.Split(',');
        for (int i = 0; i < names.Length; i++)
        {
            if (Find(names[i]) is { } slide)
            {
                slides.Add(slide);
                continue;
            }

            string joined = names[i];
            int last = Math.Min(names.Length, i + MaxNameParts);
            Slide? found = null;
            for (int j = i + 1; j < last && found is null; j++)
            {
                joined += "," + names[j];
                found = Find(joined);
                if (found is not null)
                {
                    slides.Add(found);
                    i = j;
                }
            }

            if (found is null)
            {
                ReportUnknown("page", names[i], location);
            }
        }

        return slides;

        Slide? Find(string name)
        {
            return findSlide(name) ?? findSlide(name.Trim());
        }
    }

    // The model compares the names of shows without case and ODF does not say how; the later one gets a number.
    private string UniqueName(string name)
    {
        string candidate = name;
        for (int number = 2; _presentation.CustomShows.IsNameInUse(candidate); number++)
        {
            candidate = name + " " + number.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    private void ReportUnknown(string kind, string name, DiagnosticLocation? location)
    {
        _part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.settings." + kind + ":" + name);
    }
}
