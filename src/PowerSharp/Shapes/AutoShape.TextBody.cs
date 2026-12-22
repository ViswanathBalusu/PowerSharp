// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Shapes;

// The text of an auto shape or text box (spec 09 section 3.4, FR-SHP-002; spec 11 FR-TXT-009, T11.01.08): the p:txBody of p:sp,
// held through the text-body owner contract that table cells follow too.
public sealed partial class AutoShape : ITextBodyOwner
{
    private TextBody? _textBody;

    /// <summary>
    /// Gets the text of the shape (<c>p:sp/p:txBody</c>, FR-TXT-009), or <see langword="null"/> when the shape has none. A shape
    /// read from a file has a body when the file has a <c>p:txBody</c>; one created by the shape factories has a body when the
    /// factory or <see cref="EnsureTextBody"/> made one. Reading the property creates nothing and records nothing.
    /// </summary>
    /// <remarks>
    /// The body belongs to the shape for as long as it is held: it is detached when the shape is removed from its tree and
    /// comes back with the shape when the removal is undone. A text box and an auto shape hold text the same way, and so
    /// does a placeholder, whose text is its prompt text on a layout or master (<see cref="Shape.PromptText"/>).
    /// </remarks>
    public TextBody? TextBody => _textBody;

    /// <summary>
    /// Returns the text of the shape, creating an empty one first when the shape has none (FR-TXT-009): a body with one empty
    /// paragraph and no declared properties, stored with one recorded change, so that one undo step removes it again. A shape
    /// that has a body returns it and changes nothing.
    /// </summary>
    /// <returns>The body of the shape; the same object on every later call until the shape's body is replaced.</returns>
    public TextBody EnsureTextBody()
    {
        return TextBodyOwner.Ensure(this);
    }

    /// <summary>
    /// Stores <paramref name="body"/> in the shape's slot, replacing and detaching the body it held (the contract of
    /// <see cref="ITextBodyOwner"/>). Used by <see cref="EnsureTextBody"/> and by the format readers.
    /// </summary>
    /// <param name="body">A detached body, or <see langword="null"/> to remove the body.</param>
    /// <exception cref="System.InvalidOperationException"><paramref name="body"/> already has an owner; the message names it.</exception>
    void ITextBodyOwner.SetTextBody(TextBody? body)
    {
        TextImport.Adopt(body, Presentation);
        SetChild(ref _textBody, body);
    }
}
