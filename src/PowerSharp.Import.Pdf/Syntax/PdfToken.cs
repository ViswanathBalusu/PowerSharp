// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>The kinds of token that <see cref="PdfLexer"/> reads (ISO 32000-2 section 7.2 and 7.3).</summary>
internal enum PdfTokenKind : byte
{
    /// <summary>The end of the input; the value of a default token, so a token that was never read is the end.</summary>
    EndOfInput = 0,

    /// <summary>An integer number, in <see cref="PdfToken.IntegerValue"/>.</summary>
    Integer,

    /// <summary>A real number, in <see cref="PdfToken.RealValue"/>.</summary>
    Real,

    /// <summary>A run of regular characters that is not a number: <c>obj</c>, <c>R</c>, <c>true</c>, <c>BT</c>, <c>f*</c>.</summary>
    Keyword,

    /// <summary>A name: <c>/</c> and the regular characters after it, not decoded; the content is the bytes after the solidus.</summary>
    Name,

    /// <summary>A literal string <c>(...)</c>, not decoded; the content is the bytes between the outer parentheses, escapes included.</summary>
    LiteralString,

    /// <summary>A hexadecimal string <c>&lt;...&gt;</c>, not decoded; the content is the bytes between the angle brackets.</summary>
    HexString,

    /// <summary>The array start <c>[</c>.</summary>
    ArrayStart,

    /// <summary>The array end <c>]</c>.</summary>
    ArrayEnd,

    /// <summary>The dictionary start <c>&lt;&lt;</c>.</summary>
    DictionaryStart,

    /// <summary>The dictionary end <c>&gt;&gt;</c>.</summary>
    DictionaryEnd,

    /// <summary>The brace <c>{</c> that opens a procedure of a calculator function.</summary>
    BraceOpen,

    /// <summary>The brace <c>}</c> that closes a procedure of a calculator function.</summary>
    BraceClose,

    /// <summary>A comment, returned only when the lexer is asked to; the content is the bytes after the percent sign, up to the end of the line.</summary>
    Comment,

    /// <summary>A delimiter that cannot start a token and has no partner: a <c>)</c> without a <c>(</c>, or a <c>&gt;</c> that is not part of <c>&gt;&gt;</c>. One byte long.</summary>
    Invalid,
}

/// <summary>
/// One token of PDF syntax, as <see cref="PdfLexer"/> reads it: its kind, where it is in the input, and for a number its value. A token holds offsets
/// into the span the lexer was given and no bytes, so reading one allocates nothing; <see cref="PdfLexer.GetContent"/> gives the bytes.
/// </summary>
/// <remarks>
/// <see cref="Start"/> and <see cref="Length"/> cover the whole lexeme, delimiters included. <see cref="ContentStart"/> and <see cref="ContentLength"/> cover
/// the part that the decoders of strings and names read (spec 31 FR-IMP-022 to FR-IMP-024); for the other kinds they equal the lexeme.
/// </remarks>
internal readonly struct PdfToken
{
    internal PdfToken(
        PdfTokenKind kind,
        int start,
        int length,
        int contentStart,
        int contentLength,
        long integerValue = 0,
        double realValue = 0,
        bool isRecovered = false)
    {
        Kind = kind;
        Start = start;
        Length = length;
        ContentStart = contentStart;
        ContentLength = contentLength;
        IntegerValue = integerValue;
        RealValue = realValue;
        IsRecovered = isRecovered;
    }

    /// <summary>Gets the kind of the token.</summary>
    public PdfTokenKind Kind { get; }

    /// <summary>Gets the offset of the first byte of the token in the input of the lexer; for <see cref="PdfTokenKind.EndOfInput"/> the length of the input.</summary>
    public int Start { get; }

    /// <summary>Gets the number of bytes of the token, delimiters included.</summary>
    public int Length { get; }

    /// <summary>Gets the offset of the first byte of the content.</summary>
    public int ContentStart { get; }

    /// <summary>Gets the number of bytes of the content.</summary>
    public int ContentLength { get; }

    /// <summary>Gets the value of an <see cref="PdfTokenKind.Integer"/>; 0 for other kinds.</summary>
    public long IntegerValue { get; }

    /// <summary>Gets the value of a <see cref="PdfTokenKind.Real"/>; 0 for other kinds.</summary>
    public double RealValue { get; }

    /// <summary>
    /// Gets a value that tells whether the lexer had to tolerate non-conforming syntax to read this token (it reported PS3104): a malformed number, a
    /// string that is not closed before the end of the input, or an <see cref="PdfTokenKind.Invalid"/> delimiter.
    /// </summary>
    public bool IsRecovered { get; }

    /// <summary>Gets the offset of the first byte after the token.</summary>
    public int End => Start + Length;

    /// <summary>Gets a value that tells whether the token is an integer or a real.</summary>
    public bool IsNumber => Kind is PdfTokenKind.Integer or PdfTokenKind.Real;

    /// <summary>Gets the value of a number as a <see cref="double"/>: the real value of a real, the converted integer value of an integer, 0 for other kinds.</summary>
    public double AsDouble => Kind == PdfTokenKind.Integer ? IntegerValue : RealValue;
}
