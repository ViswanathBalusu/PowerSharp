// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Content;

// Operands that a PdfValueWriter serializes (T27.09.06): the inline property lists of marked content, such as the ActualText of the outline
// fallback of restricted fonts (spec 27 FR-PDF-195, FR-PDF-197).
internal sealed partial class PdfContentWriter
{
    /// <summary>
    /// Writes an operand that is already serialized as one PDF value, such as the inline property list <c>&lt;&lt;/ActualText(…)&gt;&gt;</c> before
    /// <c>BDC</c> (ISO 32000-2 section 14.6.2); written scopes come first. The bytes are copied as they are, so they must be one complete
    /// direct value without line breaks outside strings.
    /// </summary>
    /// <param name="value">The bytes of the value, for example from a <see cref="Writer.PdfValueWriter"/> over a scratch buffer.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty.</exception>
    public void WriteSerializedOperand(ReadOnlySpan<byte> value)
    {
        if (value.IsEmpty)
        {
            throw new ArgumentException("A serialized operand has at least one byte.", nameof(value));
        }

        Materialize();
        EmitToken(value);
    }
}
