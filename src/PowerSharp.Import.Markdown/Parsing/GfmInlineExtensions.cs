// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>
/// GFM extended autolinks (GitHub Flavored Markdown Spec, section 6.9 "Autolinks (extension)"): <c>www.</c> links,
/// <c>http://</c> and <c>https://</c> links, and e-mail addresses (also with the <c>mailto:</c> and <c>xmpp:</c>
/// protocols), recognized without angle brackets.
/// </summary>
/// <remarks>
/// <para>
/// As in the reference implementation, www and URL links are recognized while the inline text is read, at a
/// <c>w</c> or <c>:</c> that follows the start of the text, white space, or one of <c>*</c>, <c>_</c>, <c>~</c>,
/// <c>(</c>, so that the characters of a link never become emphasis delimiters, and not while a bracket is open (a
/// link cannot contain a link). E-mail addresses are recognized afterwards, in runs of plain text outside links.
/// </para>
/// <para>
/// Domains follow the specification: segments of letters, digits, underscores and hyphens separated by periods,
/// no underscore in the last two segments, and at least one period for www links and e-mail addresses. A URL link
/// (<c>http://</c>, <c>https://</c>) accepts a domain without a period, as the reference implementation does
/// (<c>http://localhost:8080</c>). Every scan is linear: a domain scan is remembered and reused by any later start
/// inside it, and the trailing-parenthesis check counts the parentheses once.
/// </para>
/// </remarks>
internal sealed partial class InlineParser
{
    private int _domainFrom = -1;
    private int _domainEnd;
    private int _domainLastDot;
    private int _domainPreviousDot;
    private int _domainLastUnderscore;

    private static bool IsAsciiSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v';
    }

    private static bool IsEmailLocalCharacter(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_';
    }

    private static bool IsEmailDomainCharacter(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
    }

    /// <summary>An extended www autolink at a <c>w</c>.</summary>
    private bool ParseExtendedWww()
    {
        int start = _pos;
        if (_stack.TopBracket is not null
            || !IsAutolinkBoundary(start)
            || !_subject.AsSpan(start, _end - start).StartsWith("www.", StringComparison.Ordinal))
        {
            return false;
        }

        int domainEnd = ScanDomain(start, requirePeriod: true);
        if (domainEnd < 0)
        {
            return false;
        }

        int end = TrimAutolinkEnd(start, ExtendPath(domainEnd));
        if (end <= start)
        {
            return false;
        }

        string text = _subject.Substring(start, end - start);
        InlineItem item = Append(InlineItemKind.Autolink, start, end);
        item.AutolinkKind = AutolinkKind.ExtendedWww;
        item.Destination = "http://" + text;
        item.Literal = text;
        _pos = end;
        return true;
    }

    /// <summary>An extended URL autolink at the <c>:</c> of <c>http://</c> or <c>https://</c>; the scheme is taken back from the text before.</summary>
    private bool ParseExtendedUrl()
    {
        int colon = _pos;
        if (_stack.TopBracket is not null || colon + 3 > _end || _subject[colon + 1] != '/' || _subject[colon + 2] != '/')
        {
            return false;
        }

        InlineItem? last = _root.LastChild;
        if (last is null || last.Kind != InlineItemKind.Text || last.Literal is not null || last.End != colon)
        {
            return false;
        }

        int schemeStart = colon;
        while (schemeStart > last.Start && char.IsAsciiLetter(_subject[schemeStart - 1]))
        {
            schemeStart--;
        }

        ReadOnlySpan<char> scheme = _subject.AsSpan(schemeStart, colon - schemeStart);
        if (!(scheme.Equals("http", StringComparison.OrdinalIgnoreCase) || scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            || !IsAutolinkBoundary(schemeStart))
        {
            return false;
        }

        int domainStart = colon + 3;
        int domainEnd = ScanDomain(domainStart, requirePeriod: false);
        if (domainEnd < 0)
        {
            return false;
        }

        int end = TrimAutolinkEnd(schemeStart, ExtendPath(domainEnd));
        if (end <= domainStart)
        {
            return false;
        }

        // The scheme was read as text; it belongs to the link.
        last.End = schemeStart;
        if (last.End == last.Start)
        {
            last.Unlink();
        }

        string text = _subject.Substring(schemeStart, end - schemeStart);
        InlineItem item = Append(InlineItemKind.Autolink, schemeStart, end);
        item.AutolinkKind = AutolinkKind.ExtendedUrl;
        item.Destination = text;
        item.Literal = text;
        _pos = end;
        return true;
    }

    /// <summary>Tells whether an extended autolink may start at an offset: at the start, after white space, or after <c>*</c>, <c>_</c>, <c>~</c> or <c>(</c>.</summary>
    private bool IsAutolinkBoundary(int start)
    {
        if (start <= _start)
        {
            return true;
        }

        char before = _subject[start - 1];
        return IsAsciiSpace(before) || before is '*' or '_' or '~' or '(';
    }

    /// <summary>
    /// Scans a domain from an offset and returns its end, or -1 when it is not valid (empty, no period when one is
    /// required, or an underscore in one of the last two segments).
    /// </summary>
    private int ScanDomain(int start, bool requirePeriod)
    {
        if (_domainFrom < 0 || start < _domainFrom || start >= _domainEnd)
        {
            int i = start;
            int lastDot = -1;
            int previousDot = -1;
            int lastUnderscore = -1;
            while (i < _end)
            {
                char c = _subject[i];
                if (c == '.')
                {
                    previousDot = lastDot;
                    lastDot = i;
                    i++;
                }
                else if (c == '_')
                {
                    lastUnderscore = i;
                    i++;
                }
                else if (c == '-' || char.IsAsciiLetterOrDigit(c))
                {
                    i++;
                }
                else if (c >= '\u0080'
                    && Rune.DecodeFromUtf16(_subject.AsSpan(i, _end - i), out Rune rune, out int length) == System.Buffers.OperationStatus.Done
                    && Rune.IsLetterOrDigit(rune))
                {
                    i += length;
                }
                else
                {
                    break;
                }
            }

            _domainFrom = start;
            _domainEnd = i;
            _domainLastDot = lastDot;
            _domainPreviousDot = previousDot;
            _domainLastUnderscore = lastUnderscore;
        }

        // A scan from any offset inside the remembered one ends at the same place; only the dots and underscores
        // at or after the start count.
        int end = _domainEnd;
        if (end <= start)
        {
            return -1;
        }

        int lastPeriod = _domainLastDot >= start ? _domainLastDot : -1;
        int previousPeriod = _domainPreviousDot >= start ? _domainPreviousDot : -1;
        if (requirePeriod && lastPeriod < 0)
        {
            return -1;
        }

        int lastTwoSegmentsStart = previousPeriod >= 0 ? previousPeriod + 1 : start;
        return _domainLastUnderscore >= lastTwoSegmentsStart ? -1 : end;
    }

    /// <summary>Extends a link over the characters after the domain up to white space or <c>&lt;</c>.</summary>
    private int ExtendPath(int i)
    {
        while (i < _end && !IsAsciiSpace(_subject[i]) && _subject[i] != '<')
        {
            i++;
        }

        return i;
    }

    /// <summary>
    /// Extended autolink path validation: drops trailing <c>?</c>, <c>!</c>, <c>.</c>, <c>,</c>, <c>:</c>,
    /// <c>*</c>, <c>_</c> and <c>~</c>, a trailing entity-like <c>&amp;name;</c>, and trailing <c>)</c> that have
    /// no matching <c>(</c> in the link.
    /// </summary>
    private int TrimAutolinkEnd(int start, int end)
    {
        int opening = -1;
        int closing = 0;
        while (end > start)
        {
            char c = _subject[end - 1];
            if (c is '?' or '!' or '.' or ',' or ':' or '*' or '_' or '~')
            {
                end--;
            }
            else if (c == ';')
            {
                int j = end - 2;
                while (j > start && char.IsAsciiLetterOrDigit(_subject[j]))
                {
                    j--;
                }

                end = j < end - 2 && _subject[j] == '&' ? j : end - 1;
            }
            else if (c == ')')
            {
                if (opening < 0)
                {
                    ReadOnlySpan<char> link = _subject.AsSpan(start, end - start);
                    opening = link.Count('(');
                    closing = link.Count(')');
                }

                if (closing <= opening)
                {
                    break;
                }

                end--;
                closing--;
            }
            else
            {
                break;
            }
        }

        return end;
    }

    /// <summary>Turns the e-mail addresses in runs of plain text outside links into extended autolinks.</summary>
    private void LinkEmailAddresses()
    {
        List<(InlineItem First, InlineItem Last)> runs = [];
        Stack<InlineItem> containers = new();
        containers.Push(_root);
        while (containers.Count > 0)
        {
            InlineItem container = containers.Pop();
            InlineItem? first = null;
            InlineItem? last = null;
            for (InlineItem? item = container.FirstChild; item is not null; item = item.Next)
            {
                if (item.Kind == InlineItemKind.Text && item.Literal is null)
                {
                    if (last is not null && last.End == item.Start)
                    {
                        last = item;
                    }
                    else
                    {
                        if (first is not null)
                        {
                            runs.Add((first, last!));
                        }

                        first = item;
                        last = item;
                    }

                    continue;
                }

                if (first is not null)
                {
                    runs.Add((first, last!));
                    first = null;
                    last = null;
                }

                if (item.Kind is InlineItemKind.Emphasis or InlineItemKind.Strong or InlineItemKind.Strikethrough)
                {
                    containers.Push(item);
                }
            }

            if (first is not null)
            {
                runs.Add((first, last!));
            }
        }

        foreach ((InlineItem first, InlineItem last) in runs)
        {
            if (_subject.AsSpan(first.Start, last.End - first.Start).Contains('@'))
            {
                LinkEmailAddresses(first, last);
            }
        }
    }

    private void LinkEmailAddresses(InlineItem first, InlineItem last)
    {
        int runStart = first.Start;
        int runEnd = last.End;
        List<(int Start, int End, string Destination)>? links = null;
        int floor = runStart;
        int search = runStart;
        while (search < runEnd)
        {
            int found = _subject.AsSpan(search, runEnd - search).IndexOf('@');
            if (found < 0)
            {
                break;
            }

            int at = search + found;
            search = at + 1;
            int local = at;
            while (local > floor && IsEmailLocalCharacter(_subject[local - 1]))
            {
                local--;
            }

            if (local == at)
            {
                continue;
            }

            int end = ScanEmailDomain(at + 1, runEnd);
            if (end < 0)
            {
                continue;
            }

            int linkStart = local;
            string prefix = "mailto:";
            if (HasProtocolBefore(local, floor, "mailto:"))
            {
                linkStart = local - "mailto:".Length;
                prefix = string.Empty;
            }
            else if (HasProtocolBefore(local, floor, "xmpp:"))
            {
                linkStart = local - "xmpp:".Length;
                prefix = string.Empty;

                // An optional resource: '/' and letters, digits, '@' and '.'.
                if (end + 1 < runEnd && _subject[end] == '/')
                {
                    int r = end + 1;
                    while (r < runEnd && (char.IsAsciiLetterOrDigit(_subject[r]) || _subject[r] is '@' or '.'))
                    {
                        r++;
                    }

                    while (r > end + 1 && _subject[r - 1] == '.')
                    {
                        r--;
                    }

                    if (r > end + 1)
                    {
                        end = r;
                    }
                }
            }

            links ??= [];
            links.Add((linkStart, end, string.Concat(prefix, _subject.AsSpan(linkStart, end - linkStart))));
            floor = end;
            search = end;
        }

        if (links is null)
        {
            return;
        }

        // Rebuild the run: plain text between the links, an autolink item for each link.
        int cursor = runStart;
        foreach ((int start, int end, string destination) in links)
        {
            if (start > cursor)
            {
                first.InsertBefore(new InlineItem(InlineItemKind.Text, cursor, start));
            }

            first.InsertBefore(new InlineItem(InlineItemKind.Autolink, start, end)
            {
                AutolinkKind = AutolinkKind.ExtendedEmail,
                Destination = destination,
                Literal = _subject.Substring(start, end - start),
            });
            cursor = end;
        }

        if (cursor < runEnd)
        {
            first.InsertBefore(new InlineItem(InlineItemKind.Text, cursor, runEnd));
        }

        InlineItem item = first;
        while (true)
        {
            InlineItem? next = item.Next;
            item.Unlink();
            if (ReferenceEquals(item, last) || next is null)
            {
                break;
            }

            item = next;
        }
    }

    /// <summary>Scans the domain of an e-mail address; returns its end (a trailing period excluded) or -1.</summary>
    private int ScanEmailDomain(int i, int runEnd)
    {
        int periods = 0;
        while (true)
        {
            int segmentStart = i;
            while (i < runEnd && IsEmailDomainCharacter(_subject[i]))
            {
                i++;
            }

            if (i == segmentStart)
            {
                return -1;
            }

            if (i + 1 < runEnd && _subject[i] == '.' && IsEmailDomainCharacter(_subject[i + 1]))
            {
                periods++;
                i++;
                continue;
            }

            break;
        }

        return periods == 0 || _subject[i - 1] is '-' or '_' ? -1 : i;
    }

    /// <summary>Tells whether a protocol such as <c>mailto:</c> ends at an offset and does not follow a letter or digit.</summary>
    private bool HasProtocolBefore(int local, int floor, string protocol)
    {
        int start = local - protocol.Length;
        return start >= floor
            && _subject.AsSpan(start, protocol.Length).Equals(protocol, StringComparison.Ordinal)
            && (start == floor || !char.IsAsciiLetterOrDigit(_subject[start - 1]));
    }
}
