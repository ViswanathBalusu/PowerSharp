// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// The contract of a model node that can host a <see cref="TextBody"/>: the shape kinds that hold text (chapter 09) and table
/// cells (chapter 13), spec 11 FR-TXT-009. Shape kinds that cannot hold text do not implement it and expose no body.
/// </summary>
/// <remarks>
/// <para>
/// An implementer is a <see cref="ModelNode"/> that keeps the body in a single-child slot. It exposes the public members on its
/// own type: <c>TextBody</c> (the body or <see langword="null"/>) and <c>EnsureTextBody()</c>, which returns
/// <see cref="TextBodyOwner.Ensure(ITextBodyOwner)"/>. <see cref="SetTextBody(TextBody?)"/> stores through
/// <c>ModelNode.SetChild</c>, so that the body has the owner as its parent, a body owned elsewhere is refused and the change is
/// recorded once.
/// </para>
/// <para>
/// Example of an implementer: <c>TextBody? TextBody =&gt; _textBody;</c>,
/// <c>void ITextBodyOwner.SetTextBody(TextBody? body) =&gt; SetChild(ref _textBody, body);</c> and
/// <c>public TextBody EnsureTextBody() =&gt; TextBodyOwner.Ensure(this);</c>.
/// </para>
/// </remarks>
internal interface ITextBodyOwner
{
    /// <summary>Gets the body the owner holds, or <see langword="null"/> when it has none.</summary>
    TextBody? TextBody { get; }

    /// <summary>
    /// Stores <paramref name="body"/> in the owner's slot through <c>ModelNode.SetChild</c>, replacing and detaching the body it
    /// held. Called by <see cref="TextBodyOwner.Ensure(ITextBodyOwner)"/> and by the format readers; not by public code.
    /// </summary>
    /// <param name="body">A detached body, or <see langword="null"/> to remove the body.</param>
    /// <exception cref="InvalidOperationException"><paramref name="body"/> already has an owner; the message names it.</exception>
    void SetTextBody(TextBody? body);
}

/// <summary>The helpers behind the text-body members of the <see cref="ITextBodyOwner"/> implementers (FR-TXT-009).</summary>
internal static class TextBodyOwner
{
    /// <summary>
    /// Returns the body of <paramref name="owner"/>, creating one first when it has none: a body with one empty paragraph made by
    /// <see cref="TextBody.CreateFor(ITextBodyOwner)"/>, stored with one recorded change. The helper behind
    /// <c>EnsureTextBody()</c>.
    /// </summary>
    /// <param name="owner">The owner.</param>
    /// <returns>The body the owner holds after the call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="owner"/> is not a model node.</exception>
    /// <exception cref="InvalidOperationException">
    /// The owner did not keep the body it was given, or did not become its parent: the implementation breaks the contract.
    /// </exception>
    internal static TextBody Ensure(ITextBodyOwner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner.TextBody is { } existing)
        {
            return existing;
        }

        var body = TextBody.CreateFor(owner);
        owner.SetTextBody(body);
        if (!ReferenceEquals(owner.TextBody, body) || !ReferenceEquals(body.Parent, owner))
        {
            throw new InvalidOperationException(
                owner.GetType().Name + " did not store the text body it was given in its own slot. Implement SetTextBody with SetChild.");
        }

        return body;
    }

    /// <summary>
    /// Returns a one-line plain-text summary of <paramref name="body"/> for an accessible name (spec 09 FR-SHP-030): the text of
    /// runs and the cached text of fields, line breaks and paragraph ends as single spaces, math and preserved content left out,
    /// trimmed. <see langword="null"/> when there is no body or the summary is empty or white space.
    /// </summary>
    /// <param name="body">The body, or <see langword="null"/>.</param>
    /// <returns>The summary, or <see langword="null"/>.</returns>
    internal static string? GetSummary(TextBody? body)
    {
        if (body is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run or TextField:
                        item.AppendAgentText(builder);
                        break;
                    case LineBreak:
                        builder.Append(' ');
                        break;
                    default:
                        break;
                }
            }
        }

        string summary = builder.ToString().Trim();
        return summary.Length == 0 ? null : summary;
    }
}

/// <content>The creation of a body for an <see cref="ITextBodyOwner"/> (T11.01.08).</content>
public sealed partial class TextBody
{
    /// <summary>
    /// Creates a detached body for <paramref name="owner"/> with one empty paragraph, no declared properties and an empty list
    /// style (spec 11 section 3.2 invariant 1). The body is layout-dirty, because it is new content of the owner; readers build
    /// bodies with the constructor and mark them clean instead.
    /// </summary>
    /// <param name="owner">The node that will hold the body.</param>
    /// <returns>The body, not yet attached: the owner stores it with <see cref="ITextBodyOwner.SetTextBody(TextBody?)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="owner"/> is not a model node.</exception>
    internal static TextBody CreateFor(ITextBodyOwner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner is not ModelNode)
        {
            throw new ArgumentException(
                "A text body is hosted by a model node; " + owner.GetType().Name + " is not one.", nameof(owner));
        }

        var body = new TextBody();
        MarkLayoutDirty(body);
        return body;
    }
}
