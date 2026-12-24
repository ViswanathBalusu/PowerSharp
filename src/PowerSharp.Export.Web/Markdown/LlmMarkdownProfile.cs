// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Export.Web;

/// <summary>The document for language models (T30.21.01, FR-WEB-254, FR-WEB-255): what <see cref="MarkdownProfile.LlmFriendly"/> forces and what it writes in its own way.</summary>
/// <remarks>
/// A slide is written from this slide alone: its number, refs and texts, and pictures whose names come from their content. The start of the document has only the title, the author and the language of
/// the deck, and nothing follows the last slide. So a change after slide k leaves everything up to its end as it was, and a prompt cache stays valid.
/// </remarks>
internal static class LlmMarkdownProfile
{
    /// <summary>Gets the options that are used. The heading has the number of the slide, so there is no line for it, which could also have the count.</summary>
    public static MarkdownExportOptions Apply(MarkdownExportOptions options)
    {
        return options.Profile != MarkdownProfile.LlmFriendly ? options : options with
        {
            Flavor = MarkdownFlavor.Default,
            NewLine = MarkdownNewLine.Lf,
            IncludeRefs = true,
            ShowSlideNumbers = false,
        };
    }

    /// <summary>Gets the text of a slide heading before it is escaped: <c>Slide &lt;n&gt;: &lt;title&gt;</c>, or without a title <c>Slide &lt;n&gt;</c>.</summary>
    public static string HeadingOf(Slide slide, string? title)
    {
        string number = string.Create(CultureInfo.InvariantCulture, $"Slide {slide.Number}");
        return MarkdownWriter.HasText(title) ? number + ": " + title : number;
    }

    /// <summary>Gets the author and the language of the deck as list items; empty when it has neither.</summary>
    public static string HeaderOf(Presentation presentation, MarkdownWriter writer)
    {
        var items = new List<string>(2);
        if (MarkdownWriter.HasText(presentation.Properties.Core.Creator))
        {
            items.Add("- Author: " + writer.FormatText(presentation.Properties.Core.Creator!));
        }

        if (presentation.Properties.Core.Language is { Length: > 0 } language && LanguageTag.IsWellFormed(language))
        {
            items.Add("- Language: " + writer.FormatText(language));
        }

        return string.Join('\n', items);
    }

    /// <summary>Gets the comment with a ref, or <see langword="null"/> for a node without one. A ref has names of the grammar and numbers only, so nothing in it can end the comment.</summary>
    public static string? RefOf(object node)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? "<!-- ref: " + reference + " -->" : null;
    }
}
