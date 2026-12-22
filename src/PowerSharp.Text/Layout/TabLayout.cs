// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The tab stops of one paragraph (chapter 12 section 6.11.5, FR-LYT-197): the explicit stops and, beyond the last of them, a stop at
/// every multiple of the default tab size, all measured from the start edge of the text area.
/// </summary>
internal sealed class TabLayout : ILineTabs
{
    private const float Tolerance = 0.01f;

    private readonly ItemizedParagraph _paragraph;
    private readonly LayoutTabStop[] _stops;
    private readonly float _endPt;
    private readonly bool _wrap;
    private readonly TextLayoutRules _rules;

    internal TabLayout(ItemizedParagraph paragraph, LineAreas areas, bool wrap = true, TextLayoutRules rules = TextLayoutRules.PowerPoint)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        _paragraph = paragraph;
        _endPt = areas.First.EndPt;
        _wrap = wrap;
        _rules = rules;
        _stops = [.. paragraph.Source.Style.TabStops];
        Array.Sort(_stops, static (a, b) => a.PositionPt.CompareTo(b.PositionPt));
    }

    /// <inheritdoc />
    public LineTabStop FindNext(float penPt, int textIndex)
    {
        LayoutParagraphStyle style = _paragraph.Source.Style;
        bool powerPoint = _rules == TextLayoutRules.PowerPoint;
        float after = penPt + Tolerance;

        // PowerPoint: the left margin of a hanging indent is a stop of its own, and default stops start after it.
        float hanging = powerPoint && style.IndentPt < 0 ? style.MarginLeftPt : 0;
        float last = Math.Max(penPt, hanging);
        foreach (LayoutTabStop stop in _stops)
        {
            if (stop.PositionPt > after)
            {
                return hanging > after && hanging < stop.PositionPt ? new LineTabStop(hanging, LayoutTabAlignment.Left) : Resolve(stop, textIndex);
            }

            last = Math.Max(last, stop.PositionPt);
        }

        if (hanging > after)
        {
            return new LineTabStop(hanging, LayoutTabAlignment.Left);
        }

        float size = style.DefaultTabSizePt;
        float next = size > 0 ? (MathF.Floor((last + Tolerance) / size) + 1) * size : penPt;
        return new LineTabStop(next, LayoutTabAlignment.Left);
    }

    /// <summary>
    /// Gets the decimal separator of a language (CLDR, Latin digits; Persian and Pashto with their own sign). A table, not
    /// <see cref="System.Globalization.CultureInfo"/>, so that the layout is the same on every machine.
    /// </summary>
    internal static char DecimalSeparatorOf(string? language)
    {
        if (string.IsNullOrEmpty(language))
        {
            return '.';
        }

        string[] parts = language.Split('-', '_');
        string primary = parts[0].ToLowerInvariant();
        string region = parts.Length > 1 ? parts[^1].ToUpperInvariant() : string.Empty;
        return primary switch
        {
            "fa" or "ps" => '\u066B',
            "es" => region is "MX" or "US" or "DO" or "GT" or "HN" or "NI" or "PA" or "PR" or "SV" or "PE" ? '.' : ',',
            "de" => region is "CH" or "LI" ? '.' : ',',
            "it" => region is "CH" ? '.' : ',',
            "af" or "az" or "be" or "bg" or "bs" or "ca" or "cs" or "da" or "el" or "et" or "eu" or "fi" or "fo" or "fr" or "gl" or "hr"
                or "hu" or "hy" or "id" or "is" or "ka" or "kk" or "ky" or "lb" or "lt" or "lv" or "mk" or "nb" or "nl" or "nn" or "no"
                or "pl" or "pt" or "ro" or "ru" or "sk" or "sl" or "sq" or "sr" or "sv" or "tr" or "uk" or "uz" or "vi" => ',',
            _ => '.',
        };
    }

    private LineTabStop Resolve(LayoutTabStop stop, int textIndex)
    {
        LayoutTabAlignment alignment = stop.Alignment;
        if (_rules == TextLayoutRules.PowerPoint)
        {
            if (_paragraph.Source.Style.RightToLeft)
            {
                alignment = alignment switch
                {
                    LayoutTabAlignment.Left => LayoutTabAlignment.Right,
                    LayoutTabAlignment.Right => LayoutTabAlignment.Left,
                    _ => alignment,
                };
            }

            if (_wrap && alignment != LayoutTabAlignment.Left && stop.PositionPt > _endPt + Tolerance)
            {
                return new LineTabStop(_endPt, LayoutTabAlignment.Right);
            }
        }

        // PowerPoint: text that would pass the end of the line moves back and ends there.
        float limit = _wrap && _rules == TextLayoutRules.PowerPoint ? _endPt : float.PositiveInfinity;
        return alignment == LayoutTabAlignment.Decimal
            ? new LineTabStop(stop.PositionPt, alignment, DecimalSeparatorOf(LanguageAfter(textIndex))) { LimitPt = limit }
            : new LineTabStop(stop.PositionPt, alignment) { LimitPt = limit };
    }

    // The language of the text that the tab moves, which starts behind the tab.
    private string? LanguageAfter(int textIndex)
    {
        foreach (LayoutItem item in _paragraph.Items)
        {
            if (item.Start > textIndex)
            {
                return item.Style.Language;
            }
        }

        return _paragraph.EndItem.Style.Language;
    }
}
#pragma warning restore PSR003
