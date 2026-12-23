// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Text;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Annotations;

/// <summary>Where a link leads.</summary>
internal enum PdfLinkKind : byte
{
    /// <summary>An address outside of the document.</summary>
    External = 0,

    /// <summary>A page of the document.</summary>
    Page,

    /// <summary>The next page.</summary>
    NextPage,

    /// <summary>The previous page.</summary>
    PreviousPage,

    /// <summary>The first page.</summary>
    FirstPage,

    /// <summary>The last page.</summary>
    LastPage,
}

/// <summary>A link on a page.</summary>
/// <param name="Bounds">Its rectangle in page space.</param>
/// <param name="Areas">The corners of the areas that react, four for each, in order around the area; empty when the whole rectangle does.</param>
/// <param name="Kind">Where it leads.</param>
/// <param name="Address">The address of an external link.</param>
/// <param name="PageIndex">The index of the page of a link inside the document.</param>
internal sealed record PdfLink(PdfRectangle Bounds, ImmutableArray<PdfPoint> Areas, PdfLinkKind Kind, string? Address = null, int PageIndex = -1);

/// <summary>
/// Reads the link annotations of pages (ISO 32000-2 sections 12.5.6.5 and 12.6.4, spec 31 FR-IMP-260, FR-IMP-262). Nothing is opened or fetched: an address is kept
/// only when its scheme is allowed, and every other action is ignored.
/// </summary>
/// <param name="document">The document.</param>
/// <param name="actions">Records the actions that are ignored.</param>
internal sealed class LinkAnnotations(PdfDocument document, Actions actions)
{
    private const int NumbersPerArea = 8;
    private const int HiddenFlag = 1 << 1;
    private const int NoViewFlag = 1 << 5;

    // Corners may lie outside of the rectangle by the rounding of the program that wrote them.
    private const double Tolerance = 1;

    private readonly PdfObjectStore _store = document.Store;

    /// <summary>Gets the schemes of addresses that are allowed when nothing else is said.</summary>
    public static ImmutableArray<string> DefaultSchemes { get; } = ["http", "https", "mailto"];

    /// <summary>Reads the links of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="isImported">Tells whether the page with an index becomes a slide; <see langword="null"/> when all do.</param>
    /// <param name="schemes">The allowed schemes in lower case; <see langword="null"/> for <see cref="DefaultSchemes"/>.</param>
    /// <returns>The links in the order of the annotations. Links to other pages are left out (PS3115), and so are other schemes (PS3121).</returns>
    public IReadOnlyList<PdfLink> Read(PdfPage page, Predicate<int>? isImported = null, IReadOnlyList<string>? schemes = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        List<PdfLink> links = [];
        foreach (PdfDictionary annotation in Annotations(page))
        {
            actions.IgnoreTriggers(annotation);
            PdfDictionary? action = _store.Resolve(annotation.Get("A"u8)).AsDictionary();
            if (_store.Resolve(annotation.Get("Subtype"u8)).AsName()?.Equals("Link"u8) != true)
            {
                actions.Ignore(action);
                continue;
            }

            long flags = _store.Resolve(annotation.Get("F"u8)).AsInteger() ?? 0;
            if ((flags & (HiddenFlag | NoViewFlag)) == 0 && PdfRectangle.Read(annotation.Get("Rect"u8), _store.Resolve) is { IsEmpty: false } bounds
                && ReadTarget(action, annotation, bounds, isImported, schemes ?? DefaultSchemes) is { } link)
            {
                links.Add(link with { Areas = ReadAreas(annotation, bounds) });
            }
        }

        return links;
    }

    /// <summary>Gets the annotations of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Their dictionaries, in the order in which they are painted.</returns>
    public IEnumerable<PdfDictionary> Annotations(PdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_store.Resolve(page.Dictionary.Get("Annots"u8)) is not PdfArray list)
        {
            yield break;
        }

        for (int i = 0; i < list.Count; i++)
        {
            _store.Guard.Tick();
            if (_store.Resolve(list[i]) is PdfDictionary annotation)
            {
                yield return annotation;
            }
        }
    }

    private PdfLink? ReadTarget(PdfDictionary? action, PdfDictionary annotation, PdfRectangle bounds, Predicate<int>? isImported, IReadOnlyList<string> schemes)
    {
        if (action is null)
        {
            PdfObject? destination = annotation.Get("Dest"u8);
            return _store.Resolve(destination).IsNull ? null : ToPage(destination);
        }

        actions.IgnoreNext(action);
        string kind = actions.KindOf(action);
        switch (kind)
        {
            case "URI":
                if (ReadAddress(_store.Resolve(action.Get("URI"u8)).AsString(), schemes) is { } address)
                {
                    return new PdfLink(bounds, [], PdfLinkKind.External, address);
                }

                _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfActionIgnored);
                return null;

            case "GoTo":
                return ToPage(action.Get("D"u8));

            case "Named":
                PdfLinkKind? named = _store.Resolve(action.Get("N"u8)).AsName()?.Text switch
                {
                    "NextPage" => PdfLinkKind.NextPage,
                    "PrevPage" => PdfLinkKind.PreviousPage,
                    "FirstPage" => PdfLinkKind.FirstPage,
                    "LastPage" => PdfLinkKind.LastPage,
                    _ => null,
                };
                if (named is not null)
                {
                    return new PdfLink(bounds, [], named.Value);
                }

                break;
        }

        actions.Ignore(kind);
        return null;

        PdfLink? ToPage(PdfObject? destination)
        {
            if (document.Destinations.Resolve(destination) is { } index && isImported?.Invoke(index) != false)
            {
                return new PdfLink(bounds, [], PdfLinkKind.Page, PageIndex: index);
            }

            _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfLinkDropped);
            return null;
        }
    }

    // An address without a scheme is relative to the one that the catalog gives (section 12.6.4.8).
    private string? ReadAddress(PdfString? value, IReadOnlyList<string> schemes)
    {
        if (value is null)
        {
            return null;
        }

        string address = Decode(value.Bytes);
        if (SchemeLength(address) == 0)
        {
            PdfString? root = _store.Resolve(_store.Resolve(document.Open.Catalog.Get("URI"u8)).AsDictionary()?.Get("Base"u8)).AsString();
            if (root is null || !Uri.TryCreate(Decode(root.Bytes), UriKind.Absolute, out Uri? start) || !Uri.TryCreate(start, address, out Uri? joined))
            {
                return null;
            }

            address = joined.AbsoluteUri;
        }

        foreach (char letter in address)
        {
            if (char.IsControl(letter))
            {
                return null;
            }
        }

        ReadOnlySpan<char> scheme = address.AsSpan(0, SchemeLength(address));
        foreach (string allowed in schemes)
        {
            if (scheme.Equals(allowed, StringComparison.OrdinalIgnoreCase))
            {
                return address;
            }
        }

        return null;
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        // The standard asks for ASCII. What is not ASCII is UTF-8 in practice, and Latin-1 when it cannot be that.
        return (System.Text.Unicode.Utf8.IsValid(bytes) ? Encoding.UTF8 : Encoding.Latin1).GetString(bytes).Trim();
    }

    // RFC 3986 section 3.1; 0 when there is no scheme.
    private static int SchemeLength(string address)
    {
        for (int i = 0; i < address.Length; i++)
        {
            char letter = address[i];
            if (letter == ':')
            {
                return i;
            }

            if (!char.IsAsciiLetter(letter) && (i == 0 || !(char.IsAsciiDigit(letter) || letter is '+' or '-' or '.')))
            {
                return 0;
            }
        }

        return 0;
    }

    // Table 176: the areas are ignored when one of them leaves the rectangle.
    private ImmutableArray<PdfPoint> ReadAreas(PdfDictionary annotation, PdfRectangle bounds)
    {
        if (PdfNumbers.Read(annotation.Get("QuadPoints"u8), _store.Resolve) is not { Length: >= NumbersPerArea } numbers || numbers.Length % NumbersPerArea != 0)
        {
            return [];
        }

        ImmutableArray<PdfPoint>.Builder corners = ImmutableArray.CreateBuilder<PdfPoint>(numbers.Length / 2);
        Span<PdfPoint> area = stackalloc PdfPoint[NumbersPerArea / 2];
        for (int i = 0; i < numbers.Length; i += NumbersPerArea)
        {
            for (int j = 0; j < area.Length; j++)
            {
                area[j] = new PdfPoint(numbers[i + (2 * j)], numbers[i + (2 * j) + 1]);
                if (!(area[j].X >= bounds.X0 - Tolerance && area[j].X <= bounds.X1 + Tolerance && area[j].Y >= bounds.Y0 - Tolerance && area[j].Y <= bounds.Y1 + Tolerance))
                {
                    return [];
                }
            }

            // The standard numbers the corners around the area; most files give the two upper ones, then the two lower ones.
            if (IsCrossed(area))
            {
                (area[2], area[3]) = (area[3], area[2]);
            }

            corners.AddRange(area);
        }

        return corners.MoveToImmutable();
    }

    // Whether the second and the fourth side cut each other.
    private static bool IsCrossed(ReadOnlySpan<PdfPoint> p)
    {
        return Side(p[1], p[2], p[3]) * Side(p[1], p[2], p[0]) < 0 && Side(p[3], p[0], p[1]) * Side(p[3], p[0], p[2]) < 0;

        static double Side(PdfPoint from, PdfPoint to, PdfPoint point)
        {
            return ((to.X - from.X) * (point.Y - from.Y)) - ((to.Y - from.Y) * (point.X - from.X));
        }
    }
}
