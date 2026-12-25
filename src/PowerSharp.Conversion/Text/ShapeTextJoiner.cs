// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Conversion;

/// <summary>
/// Joins the texts of the shapes of one page into the text of the page (spec 34 section 6.5 rules 1 and 5): shapes are separated by LF and the
/// text of the page has no trailing LF. The model path (<see cref="DocumentOrderExtractor"/>) and the fast path (<see cref="FastTextExtractor"/>)
/// both join with it, so that they cannot differ in how shapes are separated.
/// </summary>
internal sealed class ShapeTextJoiner
{
    private readonly StringBuilder _builder = new();
    private bool _first = true;

    /// <summary>Adds the text of the next shape in z-order.</summary>
    /// <param name="shapeText">The text of the shape: its paragraphs joined by LF. A shape without any character is not added by the callers.</param>
    internal void Add(string shapeText)
    {
        Separate();
        _ = _builder.Append(shapeText);
    }

    /// <summary>Adds the text of the next shape in z-order.</summary>
    /// <param name="shapeText">The text of the shape, which is copied; it has a character.</param>
    internal void Add(StringBuilder shapeText)
    {
        Separate();
        _ = _builder.Append(shapeText);
    }

    /// <summary>Gets the text of the page.</summary>
    /// <returns>The shape texts separated by LF, without a trailing LF (rule 5: a shape whose text ends in empty paragraphs does not leave one); empty when no shape was added.</returns>
    internal string Build()
    {
        int end = _builder.Length;
        while (end > 0 && _builder[end - 1] == '\n')
        {
            end--;
        }

        return _builder.ToString(0, end);
    }

    private void Separate()
    {
        if (!_first)
        {
            _ = _builder.Append('\n');
        }

        _first = false;
    }
}
