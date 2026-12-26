// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// Gives elements numbers so that two with the same number match the same selectors. A selector of this importer looks at the names, IDs and classes of an element and of those around it and at
/// nothing else (<see cref="CompoundSelector"/>), so the number stands for these. It belongs to one tree and one set of style sheets.
/// </summary>
/// <param name="usesIds">Whether a selector names an ID.</param>
/// <param name="usesClasses">Whether a selector names a class.</param>
internal sealed class ElementPaths(bool usesIds, bool usesClasses)
{
    /// <summary>The number of an element that nothing is remembered for.</summary>
    internal const int Unknown = -1;

    private const int MaxPaths = 16_384;

    private readonly Dictionary<(int Parent, string Name, string? Id, string? Classes), int> _numbers = [];
    private readonly List<HtmlNode> _open = [];

    /// <summary>Gets the number of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The number, or <see cref="Unknown"/> once a document has too many different ones.</returns>
    internal int Of(HtmlNode element)
    {
        if (ReferenceEquals(element.PathOwner, this))
        {
            return element.Path;
        }

        _open.Clear();
        HtmlNode? node = element;
        for (; node is { Kind: HtmlNodeKind.Element } && !ReferenceEquals(node.PathOwner, this); node = node.Parent)
        {
            _open.Add(node);
        }

        int path = node is { Kind: HtmlNodeKind.Element } ? node.Path : 0;
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            path = Below(path, _open[i]);
            _open[i].PathOwner = this;
            _open[i].Path = path;
        }

        return path;
    }

    private int Below(int parent, HtmlNode element)
    {
        if (parent == Unknown)
        {
            return Unknown;
        }

        (int, string, string?, string?) key = (parent, element.Name ?? string.Empty, usesIds ? element.GetAttribute("id") : null, usesClasses ? element.GetAttribute("class") : null);
        if (_numbers.TryGetValue(key, out int known))
        {
            return known;
        }

        if (_numbers.Count >= MaxPaths)
        {
            return Unknown;
        }

        int number = _numbers.Count + 1;
        _numbers.Add(key, number);
        return number;
    }
}
