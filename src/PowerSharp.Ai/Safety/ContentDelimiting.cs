// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai;

/// <summary>A piece of a document that goes into a prompt.</summary>
/// <param name="Name">The name that the program gives it.</param>
/// <param name="Text">The text.</param>
/// <param name="IsMarkup">Whether the text is the markup of translation segments, whose marks the model has to see as they are. The text between the marks is escaped already.</param>
internal readonly record struct PromptContent(string Name, string Text, bool IsMarkup = false);

/// <summary>Puts content of documents into prompts: only as data in a block that the content cannot end (spec 39 section 6 rule SAF1, FR-AIS-200, T39.14.01).</summary>
internal static partial class ContentDelimiting
{
    [GeneratedRegex("""<(?!(?:r|f) id="[0-9]{1,9}">|/(?:r|f)>|(?:br|x) id="[0-9]{1,9}"/>)""", RegexOptions.CultureInvariant)]
    private static partial Regex ForeignMark();

    /// <summary>Appends content in its block.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="content">The content.</param>
    /// <exception cref="ArgumentException">Markup has something in angle brackets that is not a mark of a segment.</exception>
    internal static void Append(StringBuilder prompt, PromptContent content)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        if (!content.IsMarkup)
        {
            UntrustedText.AppendBlock(prompt, content.Text);
            return;
        }

        if (ForeignMark().IsMatch(content.Text))
        {
            throw new ArgumentException("The markup has something in angle brackets that is not a mark of a segment.", nameof(content));
        }

        _ = prompt.Append(UntrustedText.Open).Append(content.Text).Append(UntrustedText.Close);
    }
}
