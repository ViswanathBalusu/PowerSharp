// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// A run of text with one set of run properties (<c>a:r</c>, <c>CT_RegularTextRun</c> of ECMA-376-1; spec 11 section 3.3,
/// FR-TXT-002).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> never holds U+000A, U+000D, U+000B, U+2028 or U+2029: a paragraph break is a new <see cref="Paragraph"/> and a
/// line break is a <see cref="LineBreak"/> item (spec 11 section 3.2 invariant 2, FR-TXT-003). It holds only characters that
/// XML 1.0 allows and no unpaired surrogate; U+0009 is allowed and is laid out as a tab (invariant 3, FR-TXT-004). Every other
/// character, white space included, is kept exactly.
/// </para>
/// <para>
/// <see cref="Properties"/> is owned by the run from its creation and is never replaced and never <see langword="null"/>; it
/// declares nothing until a value is set.
/// </para>
/// </remarks>
public sealed partial class Run : InlineItem
{
    private string _text;

    /// <summary>Initializes a detached run.</summary>
    /// <param name="text">The text; it may be empty.</param>
    /// <param name="properties">
    /// The run properties to copy, or <see langword="null"/> to declare none. The run owns a copy of the declared values and
    /// preserved content; <paramref name="properties"/> itself is not attached and can be passed while another node owns it.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired
    /// surrogate; the message names the code point and its index.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> <paramref name="text"/> is longer than <c>Text.MaxRunLength</c> (1,048,576 UTF-16 units).</exception>
    public Run(string text, RunProperties? properties = null)
    {
        TextValidation.ThrowIfInvalidRunText(text, nameof(text));
        TextLimits.RequireRunLength(null, text.Length);
        _text = text;
        Properties = Adopt(CopyOrCreate(properties));
    }

    /// <summary>
    /// Gets or sets the text of the run (<c>a:t</c>). Setting it to a different value records one change and marks the text body
    /// layout-dirty (FR-TXT-014). The proofing marks <c>err</c> and <c>dirty</c> of the old text go with it (FR-TXT-212).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired surrogate; the
    /// message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The value is longer than <c>Text.MaxRunLength</c> (1,048,576 UTF-16 units); PS1111 is reported and nothing changes.</exception>
    public string Text
    {
        get => _text;
        set
        {
            TextValidation.ThrowIfInvalidRunText(value, nameof(value));
            if (string.Equals(_text, value, StringComparison.Ordinal))
            {
                return;
            }

            if (Properties.Dirty is null && Properties.SpellingError is null)
            {
                SetTextKeepingMarks(value);
                return;
            }

            // The limits refuse the text before anything changes, and the whole is one change.
            using var batch = ChangeBatch.Begin(this);
            SetTextKeepingMarks(value);
            Properties.Dirty = null;
            Properties.SpellingError = null;
        }
    }

    /// <summary>Gets the declared run properties (<c>a:rPr</c>).</summary>
    public RunProperties Properties { get; }

    /// <summary>Gets the length of <see cref="Text"/>: a run contributes its text to agent text (spec 11 section 6.5).</summary>
    public override int AgentLength => _text.Length;

    /// <inheritdoc/>
    internal override string DiagnosticName => "Run";

    /// <summary>
    /// Sets the text and leaves the proofing marks: for readers, which set it after the properties, and for splitting, which gives each
    /// half everything the run declares (FR-TXT-214).
    /// </summary>
    /// <param name="text">The text.</param>
    internal void SetTextKeepingMarks(string text)
    {
        TextValidation.ThrowIfInvalidRunText(text, nameof(text));
        TextLimits.RequireRunLength(this, text.Length);
        ModelProperty.Set(this, ref _text, text);
    }

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append(_text);
    }
}
