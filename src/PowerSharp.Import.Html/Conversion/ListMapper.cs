// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>The counter of one <c>ol</c>, <c>ul</c> or <c>menu</c> element.</summary>
/// <param name="element">The element, or <see langword="null"/> for the list items without a list.</param>
/// <param name="style">The computed style of the element.</param>
/// <param name="start">The number of the first item.</param>
internal sealed class ListState(HtmlNode? element, ComputedStyle style, int start)
{
    /// <summary>Gets the list element.</summary>
    internal HtmlNode? Element { get; } = element;

    /// <summary>Gets the computed style of the list element.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets or sets the number of the next item.</summary>
    internal int Next { get; set; } = start;

    /// <summary>Gets or sets the number that the current sequence of numbered paragraphs starts with.</summary>
    internal int SequenceStart { get; set; } = start;

    /// <summary>Gets or sets a value indicating whether the next numbered paragraph has to start a new sequence, because a paragraph without a number stands between.</summary>
    internal bool IsInterrupted { get; set; } = true;

    /// <summary>Gets or sets what identifies the current sequence.</summary>
    internal object? Sequence { get; set; }

    /// <summary>Gets or sets the numbering of the current sequence, or <see langword="null"/> before the first number.</summary>
    internal AutoNumberScheme? Scheme { get; set; }
}

/// <summary>Maps the lists of HTML to bullets and automatic numbering (FR-IMP-363, SR-IMP-076).</summary>
/// <remarks>
/// The paragraphs of a numbered list count on as long as they declare the same start value. So every item of a list declares the start of its sequence, and an item
/// that <c>value</c> renumbers, or one after a paragraph without a number, starts a new sequence with its own number. Two lists with the same kind of number and
/// the same start value and no paragraph between them count as one, because DrawingML has nothing that separates them.
/// </remarks>
internal static class ListMapper
{
    private static readonly TextFont s_arial = new("Arial");
    private static readonly TextFont s_courier = new("Courier New");

    /// <summary>Tells whether an element is a list.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> for <c>ul</c>, <c>ol</c>, <c>menu</c> and <c>dir</c>.</returns>
    internal static bool IsList(HtmlNode element)
    {
        return element.Name is "ul" or "ol" or "menu" or "dir";
    }

    /// <summary>Starts to count the items of a list.</summary>
    /// <param name="element">The list element.</param>
    /// <param name="style">Its computed style.</param>
    /// <param name="report">Reports the name of a feature that is ignored.</param>
    /// <returns>The state.</returns>
    internal static ListState Open(HtmlNode element, ComputedStyle style, Action<string> report)
    {
        if (!element.IsElement("ol"))
        {
            return new ListState(element, style, 1);
        }

        if (element.GetAttribute("reversed") is not null)
        {
            report("reversed");
        }

        return new ListState(element, style, element.GetAttribute("start") is { } start && TryParseInteger(start, out int number) ? number : 1);
    }

    /// <summary>Makes the marker of the next item of a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="item">The <c>li</c> element.</param>
    /// <param name="style">Its computed style.</param>
    /// <param name="report">Reports the name of a feature that is ignored.</param>
    /// <returns>The marker.</returns>
    internal static ListMarker Next(ListState list, HtmlNode item, ComputedStyle style, Action<string> report)
    {
        int number = list.Next;
        if (item.GetAttribute("value") is { } value && TryParseInteger(value, out int renumbered))
        {
            if (renumbered != number && renumbered == list.SequenceStart && !list.IsInterrupted)
            {
                // The paragraphs would count on, because they declare the same start value.
                report("value");
            }

            list.IsInterrupted |= renumbered != number;
            number = renumbered;
        }

        list.Next = number == int.MaxValue ? number : number + 1;
        string type = TypeOf(list, item, style);
        ListMarker? marker = type switch
        {
            "none" => new ListMarker(new Bullet.None(), null),
            "disc" => new ListMarker(new Bullet.Character("\u2022"), s_arial),
            "circle" => new ListMarker(new Bullet.Character("o"), s_courier),
            "square" => new ListMarker(new Bullet.Character("\u25AA"), s_arial),
            _ => null,
        };
        if (marker is not null)
        {
            list.IsInterrupted = true;
            return marker;
        }

        AutoNumberScheme? scheme = type switch
        {
            "decimal" => AutoNumberScheme.ArabicPeriod,
            "lower-alpha" or "lower-latin" => AutoNumberScheme.AlphaLcPeriod,
            "upper-alpha" or "upper-latin" => AutoNumberScheme.AlphaUcPeriod,
            "lower-roman" => AutoNumberScheme.RomanLcPeriod,
            "upper-roman" => AutoNumberScheme.RomanUcPeriod,
            _ => null,
        };
        if (scheme is null)
        {
            report("list-style-type");
            scheme = AutoNumberScheme.ArabicPeriod;
        }

        // Another kind of number starts a sequence of its own.
        if (list.IsInterrupted || list.Scheme != scheme)
        {
            list.SequenceStart = number;
            list.Scheme = scheme;
            list.Sequence = new object();
        }

        int start = Math.Clamp(list.SequenceStart, 1, short.MaxValue);
        if (start != list.SequenceStart)
        {
            report("start");
        }

        list.IsInterrupted = false;
        return new ListMarker(new Bullet.AutoNumber(scheme.Value, start), null, number, list.Sequence);
    }

    // The type attribute is a presentational hint: any author CSS that sets the marker on the element or one nearer to the item wins.
    private static string TypeOf(ListState list, HtmlNode item, ComputedStyle style)
    {
        bool isOwn = style.ListStyleType != list.Style.ListStyleType || style.OriginOf(CssProperty.ListStyleType) != list.Style.OriginOf(CssProperty.ListStyleType);
        if (!isOwn && item.GetAttribute("type") is { } ownType && FromAttribute(ownType) is { } fromItem)
        {
            return fromItem;
        }

        return !isOwn && list.Style.OriginOf(CssProperty.ListStyleType) != StyleOrigin.Author && list.Element?.GetAttribute("type") is { } listType && FromAttribute(listType) is { } fromList
            ? fromList
            : style.ListStyleType;
    }

    private static string? FromAttribute(string type)
    {
        return type switch
        {
            "1" => "decimal",
            "a" => "lower-alpha",
            "A" => "upper-alpha",
            "i" => "lower-roman",
            "I" => "upper-roman",
            _ => type.ToLowerInvariant() is "disc" or "circle" or "square" or "none" ? type.ToLowerInvariant() : null,
        };
    }

    // The rules for parsing integers of WHATWG HTML 2.3.4.1: white space, a sign and digits, whatever follows.
    private static bool TryParseInteger(string text, out int value)
    {
        ReadOnlySpan<char> rest = text.AsSpan().TrimStart(" \t\n\f\r");
        int length = rest is ['+' or '-', ..] ? 1 : 0;
        while (length < rest.Length && char.IsAsciiDigit(rest[length]))
        {
            length++;
        }

        return int.TryParse(rest[..length], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }
}
