// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Web.Html;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>
/// Nests list paragraphs (T30.03.01, spec 30 section 6.3): a deeper level opens a list inside the last item, a shallower one closes lists down to it, and
/// another kind or numbering scheme at the same level closes the list and opens a new one.
/// </summary>
internal sealed class ListNester
{
    private readonly HtmlWriter _writer;
    private readonly Stack<OpenList> _lists = [];

    /// <summary>Creates a nester.</summary>
    /// <param name="writer">The writer.</param>
    public ListNester(HtmlWriter writer)
    {
        _writer = writer;
    }

    /// <summary>Opens the item of a paragraph, whose attributes and content the caller writes. The item stays open for deeper lists.</summary>
    /// <param name="level">The level of the paragraph.</param>
    /// <param name="scheme">The numbering scheme, or <see langword="null"/> for a bullet.</param>
    /// <param name="number">The number of the paragraph in its list.</param>
    public void BeginItem(int level, AutoNumberScheme? scheme = null, int number = 1)
    {
        while (_lists.TryPeek(out OpenList? inner) && (inner.Level > level || (inner.Level == level && inner.Scheme != scheme)))
        {
            CloseList();
        }

        if (_lists.TryPeek(out OpenList? list) && list.Level == level)
        {
            _ = _writer.EndElement().NewLine();
        }
        else
        {
            list = new OpenList(level, scheme) { Next = number };
            _lists.Push(list);
            BeginList(scheme, number);
        }

        _ = _writer.StartElement("li");
        if (scheme is not null)
        {
            if (list.Next != number)
            {
                _ = _writer.Attribute("value", number.ToString(CultureInfo.InvariantCulture));
            }

            list.Next = number + 1;
        }
    }

    /// <summary>Closes all lists: a paragraph without a bullet follows, or the text ends.</summary>
    public void Close()
    {
        while (_lists.Count > 0)
        {
            CloseList();
        }
    }

    private void BeginList(AutoNumberScheme? scheme, int start)
    {
        if (scheme is null)
        {
            _ = _writer.StartElement("ul").NewLine();
            return;
        }

        _ = _writer.StartElement("ol");
        if (GetType(scheme.Value) is { } type)
        {
            _ = _writer.Attribute("type", type);
        }

        if (start != 1)
        {
            _ = _writer.Attribute("start", start.ToString(CultureInfo.InvariantCulture));
        }

        _ = _writer.NewLine();
    }

    private void CloseList()
    {
        _ = _lists.Pop();
        _ = _writer.EndElement().NewLine().EndElement().NewLine();
    }

    // HTML has five types; the others count in the numbers of the page.
    private static string? GetType(AutoNumberScheme scheme)
    {
        return scheme switch
        {
            AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaLcParenR or AutoNumberScheme.AlphaLcPeriod => "a",
            AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.AlphaUcParenR or AutoNumberScheme.AlphaUcPeriod => "A",
            AutoNumberScheme.RomanLcParenBoth or AutoNumberScheme.RomanLcParenR or AutoNumberScheme.RomanLcPeriod => "i",
            AutoNumberScheme.RomanUcParenBoth or AutoNumberScheme.RomanUcParenR or AutoNumberScheme.RomanUcPeriod => "I",
            _ => null,
        };
    }

    private sealed record OpenList(int Level, AutoNumberScheme? Scheme)
    {
        public int Next { get; set; }
    }
}
