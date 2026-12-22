// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

// The title of a page (FR-DOM-007, T09.29.02).
public abstract partial class SlideBase
{
    /// <summary>
    /// Gets the plain text of the first title or centred-title placeholder of the page in z-order (FR-DOM-007).
    /// </summary>
    /// <returns>The text, paragraphs and line breaks separated by LF, or <see langword="null"/> when the page has no title placeholder or it is empty.</returns>
    public string? GetTitle()
    {
        return FindTitleShape() is ITextBodyOwner { TextBody: { } body } && AgentText.GetText(body) is { Length: > 0 } text ? text : null;
    }

    // The one title lookup of the model: the first title or centred-title placeholder, at any depth, in paint order.
    internal Shape? FindTitleShape()
    {
        foreach (Shape shape in Shapes.Descendants())
        {
            if (shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle })
            {
                return shape;
            }
        }

        return null;
    }
}
