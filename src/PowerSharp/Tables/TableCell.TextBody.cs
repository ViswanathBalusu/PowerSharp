// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Tables;

// The text of a table cell (spec 13 section 3.3, FR-TBL-007, FR-TBL-101; spec 11 FR-TXT-009, T13.19.01): the a:txBody of a:tc, held through the
// text-body owner contract that the shapes that hold text follow too.
public sealed partial class TableCell : ITextBodyOwner
{
    private TextBody? _textBody;

    /// <summary>
    /// Gets the text of the cell (<c>a:tc/a:txBody</c>, FR-TXT-009, FR-TBL-101), or <see langword="null"/> when the cell has none. A cell read from a file has a
    /// body: the one of the file, or an empty one with one paragraph for a cell that had none (FR-TBL-007, PS1307). A cell made in memory has a body when
    /// <see cref="EnsureTextBody"/> or the code that made it created one. Reading the property creates nothing and records nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every cell of a merged area keeps its own body (FR-TBL-029); the text that the area shows is that of its <see cref="MergeOrigin"/>, and the text of a
    /// continuation cell is not drawn, not described to agents and not counted. The body is the cell's own whatever the merge state, so that the text of a continuation
    /// cell survives a round trip and an unmerge.
    /// </para>
    /// <para>
    /// The body belongs to the cell for as long as it is held: it goes with the cell when its row or column is removed and comes back when the removal is undone.
    /// The ref step to it is <c>cell:r{row}c{column}/text</c>; the ref of a continuation cell names the origin of its area, so the body of a continuation cell has
    /// no ref of its own.
    /// </para>
    /// </remarks>
    public TextBody? TextBody => _textBody;

    /// <summary>
    /// Returns the text of the cell, creating an empty one first when the cell has none (FR-TXT-009): a body with one empty paragraph and no declared properties, stored
    /// with one recorded change, so that one undo step removes it again. A cell that has a body returns it and changes nothing.
    /// </summary>
    /// <returns>The body of the cell; the same object on every later call until the cell's body is replaced.</returns>
    public TextBody EnsureTextBody()
    {
        return TextBodyOwner.Ensure(this);
    }

    /// <summary>
    /// Stores <paramref name="body"/> in the cell's slot, replacing and detaching the body it held (the contract of <see cref="ITextBodyOwner"/>). Used by
    /// <see cref="EnsureTextBody"/> and by the format readers. A body that replaces the <c>a:txBody</c> that a reader kept as <see cref="PreservedTextBody"/> takes
    /// the place of that payload in the same change, so that the element is not written twice.
    /// </summary>
    /// <param name="body">A detached body, or <see langword="null"/> to remove the body.</param>
    /// <exception cref="System.InvalidOperationException"><paramref name="body"/> already has an owner; the message names it. Nothing changes.</exception>
    void ITextBodyOwner.SetTextBody(TextBody? body)
    {
        TextImport.Adopt(body, Presentation);
        if (body is null || PreservedTextBody is null)
        {
            _ = SetChild(ref _textBody, body);
            return;
        }

        using var batch = ChangeBatch.Begin(this);
        if (SetChild(ref _textBody, body))
        {
            PreservedTextBody = null;
        }
    }
}
