// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Shapes;

// The placeholder marker of a shape and the prompt text of layout and master placeholders (spec 07 section 4.6, T07.02.02,
// FR-DOM-100, FR-DOM-108, SR-DOM-030). The matching of a marker to its counterpart on the layout or master is
// the placeholder matcher (T07.02.03); the chain and the effective values that walk it are T07.02.04.
public abstract partial class Shape
{
    private Placeholder? _placeholder;

    /// <summary>
    /// Gets or sets the placeholder marker of the shape (<c>p:nvPr/p:ph</c>, FR-DOM-100), or <see langword="null"/> when the
    /// shape is not a placeholder; assigning <see langword="null"/> clears the marker.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <see cref="PowerSharp.Placeholder"/> is an immutable value, so the property holds what was assigned: change one member
    /// by assigning <c>marker with { … }</c>. Assigning a value equal to the current one changes nothing. A change is one
    /// mutation of the presentation: it raises <see cref="PowerSharp.Presentation.Version"/> once, and because the placeholder
    /// chain and every effective value are cached per presentation version (FR-DOM-105), the next read finds the shape bound
    /// to its new counterpart, or no longer bound.
    /// </para>
    /// <para>
    /// The marker alone does not move any declared value: clearing it does not first copy the shape's effective values into
    /// declared ones (FR-DOM-109, which the operations that clear a marker apply), so a shape that inherited its frame or
    /// text formatting from its layout looks different afterwards.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The type, orientation or size of the new value is not a member of its enumeration. Nothing changes.
    /// </exception>
    public Placeholder? Placeholder
    {
        get => _placeholder;
        set
        {
            if (value is { } marker)
            {
                ModelProperty.ThrowIfUndefined(marker.Type, nameof(value));
                ModelProperty.ThrowIfUndefined(marker.Orientation, nameof(value));
                ModelProperty.ThrowIfUndefined(marker.Size, nameof(value));
            }

            ModelProperty.Set(this, ref _placeholder, value);
        }
    }

    /// <summary>
    /// Gets the prompt text of a placeholder of a layout, a master, the notes master or the handout master (FR-DOM-108): the
    /// text its text body holds, which editors show in an empty placeholder of a slide as the hint to fill in. It is
    /// <see langword="null"/> for a shape that is not a placeholder, for a placeholder of a slide or a notes slide, for a
    /// shape that is not attached to a page, and for a placeholder that has no text.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The text is the agent text of the body (spec 11 section 6.5): paragraphs are joined by <c>\n</c>, line breaks are
    /// <c>\n</c>, a field contributes its cached text, and math and preserved items contribute U+FFFC. Whether the text is a
    /// custom prompt (<see cref="PowerSharp.Placeholder.HasCustomPrompt"/>) or the editor's default text is not decided
    /// here: the value is the text the file stores.
    /// </para>
    /// <para>
    /// The property is derived from the owning page and the text body, so reading it records nothing and following a
    /// shape to another page changes it. Prompt text is never drawn on a slide (RR-DOM-003) and is not editable here: change
    /// the text of the placeholder through its text body.
    /// </para>
    /// </remarks>
    public string? PromptText => IsPromptTextPlaceholder && this is ITextBodyOwner owner ? ReadPromptText(owner.TextBody) : null;

    /// <summary>
    /// Explains how the placeholder finds its parent (FR-DOM-110): the rule of spec 07 section 6.1 that bound it, the parent
    /// and the placeholders that rule considered, searched on the layout of a slide, the master of a layout or the notes master
    /// of a notes slide.
    /// </summary>
    /// <returns>
    /// The binding. A shape that is not a placeholder, a placeholder of a master, a shape that is not attached to a page and a
    /// page without a counterpart page give <see cref="PlaceholderBindingRule.None"/> and no counterpart. Slides are searched
    /// on their layout once slides are bound to one (T07.09.01); until then their binding has no counterpart.
    /// </returns>
    /// <remarks>
    /// The explanation reads the model and records and reports nothing; it is not cached, so it is meant for diagnostics, the
    /// command line and agent views, not for hot paths.
    /// </remarks>
    public PlaceholderBinding ExplainPlaceholderBinding()
    {
        return PlaceholderMatcher.Match(this, PlaceholderMatcher.FindCounterpart(this));
    }

    /// <summary>
    /// Returns the parent placeholder of the shape (FR-DOM-105): the placeholder of the layout that a slide placeholder is
    /// bound to, the placeholder of the master that a layout placeholder is bound to, or the notes-master placeholder of a
    /// notes-slide placeholder, by the rules of spec 07 section 6.1.
    /// </summary>
    /// <returns>
    /// The parent; <see langword="null"/> for a shape that is not a placeholder, a placeholder that no counterpart matches, a
    /// placeholder of a master and a shape that is not attached to a page. Slides have parents once they are bound to a layout
    /// (T07.09.01).
    /// </returns>
    /// <remarks>
    /// The result is cached per presentation version (FR-ARC-031): it is computed once per version and any change of the model
    /// makes the next call match again. <see cref="ExplainPlaceholderBinding"/> tells why the parent is what it is.
    /// </remarks>
    public Shape? GetPlaceholderParent()
    {
        return PlaceholderChain.GetParent(this);
    }

    /// <summary>
    /// Returns the placeholder chain of the shape (FR-DOM-105): the placeholders it inherits from, nearest first, without the
    /// shape itself. A slide placeholder gives its layout placeholder and that placeholder's master placeholder, a layout
    /// placeholder its master placeholder and a notes-slide placeholder its notes-master placeholder; the chain stops at the
    /// first placeholder without a parent.
    /// </summary>
    /// <returns>
    /// The read-only chain; empty when <see cref="GetPlaceholderParent"/> is <see langword="null"/>. The first element is the
    /// parent. Never <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// The result is cached per presentation version (FR-ARC-031): until the model changes, every call returns the same
    /// instance, and after a change the next call walks the chain again. The list is a snapshot and does not follow later edits.
    /// </remarks>
    public IReadOnlyList<Shape> GetPlaceholderChain()
    {
        return PlaceholderChain.GetChain(this);
    }

    /// <summary>
    /// Gets a value indicating whether the shape is a placeholder on a layout, a master, the notes master or the handout master:
    /// the placeholders whose text is prompt text (FR-DOM-108). Slide and notes-slide placeholders hold content, and a shape that is
    /// not attached to a page cannot tell.
    /// </summary>
    internal bool IsPromptTextPlaceholder =>
        _placeholder is not null
        && FindAncestor<SlideBase>() is { Kind: PageKind.Layout or PageKind.Master or PageKind.NotesMaster or PageKind.HandoutMaster };

    /// <summary>
    /// Returns the agent text of <paramref name="body"/> for <see cref="PromptText"/>: paragraphs joined by <c>\n</c>, each
    /// item contributing its agent text.
    /// </summary>
    /// <param name="body">The text body, or <see langword="null"/>.</param>
    /// <returns>The text, or <see langword="null"/> when there is no body or the text is empty.</returns>
    internal static string? ReadPromptText(TextBody? body)
    {
        if (body is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
            }

            foreach (InlineItem item in body.Paragraphs[i].Items)
            {
                item.AppendAgentText(builder);
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }
}
