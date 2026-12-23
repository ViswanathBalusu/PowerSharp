// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>An operand of a content stream: a number, or another object.</summary>
/// <param name="Value">The object, or <see langword="null"/> for a number.</param>
/// <param name="Number">The number; 0 for another object.</param>
internal readonly record struct ContentOperand(PdfObject? Value, double Number)
{
    /// <summary>Gets a value that tells whether the operand is a number.</summary>
    public bool IsNumber => Value is null;
}

/// <summary>
/// Splits a content stream into operators with their operands (ISO 32000-2 section 7.8.2, spec 31 FR-IMP-120).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryRead"/> returns only operators that the standard defines, with operands of the right number and types. Anything else is skipped with PS3107,
/// which names the operator; unknown operators between <c>BX</c> and <c>EX</c> are skipped silently. The compatibility operators themselves are returned.
/// An inline image is one operator, whose dictionary and data are in <see cref="Image"/>.
/// </para>
/// <para>
/// At most <see cref="MaxOperands"/> operands are kept; an operator after more of them is skipped. The parser never throws for damaged input.
/// </para>
/// </remarks>
internal ref struct ContentParser
{
    /// <summary>The most operands of an operator: 32 components of a DeviceN color and a name, with room for errors.</summary>
    public const int MaxOperands = 64;

    private const int MaxReportedName = 32;

    private readonly ReadOnlySpan<byte> _data;
    private readonly PdfNameTable _names;
    private readonly LimitGuard _guard;
    private readonly PdfImportLimits _limits;
    private readonly ContentOperand[] _operands = new ContentOperand[MaxOperands];
    private PdfLexer _lexer;
    private int _count;
    private int _compatibility;

    /// <summary>Initializes a parser at the start of a content stream.</summary>
    /// <param name="data">The decoded content.</param>
    /// <param name="names">The name table of the document.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    public ContentParser(ReadOnlySpan<byte> data, PdfNameTable names, LimitGuard guard, PdfImportLimits limits)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        _data = data;
        _names = names;
        _guard = guard;
        _limits = limits;
        _lexer = new PdfLexer(data, guard.Aggregator);
        Image = null;
    }

    /// <summary>Gets the operands of the operator that was read last.</summary>
    public readonly ReadOnlySpan<ContentOperand> Operands => _operands.AsSpan(0, _count);

    /// <summary>Gets the inline image, when the operator that was read last is <see cref="PdfOperator.InlineImage"/>.</summary>
    public InlineImage? Image { get; private set; }

    /// <summary>Gets the offset of the next byte to read.</summary>
    public readonly int Position => _lexer.Position;

    /// <summary>Reads the next operator.</summary>
    /// <param name="info">The operator.</param>
    /// <returns><see langword="false"/> at the end of the content.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The time budget of the operation is spent.</exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public bool TryRead(out PdfOperatorInfo info)
    {
        _count = 0;
        Image = null;
        bool valid = true;
        while (true)
        {
            _guard.Tick();
            PdfToken token = _lexer.Next();
            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    // Operands without an operator say nothing.
                    _count = 0;
                    info = null!;
                    return false;

                case PdfTokenKind.Integer:
                case PdfTokenKind.Real:
                    Add(new ContentOperand(null, token.AsDouble), ref valid);
                    break;

                case PdfTokenKind.Keyword:
                    ReadOnlySpan<byte> word = _lexer.GetContent(token);
                    if (Constant(word) is { } constant)
                    {
                        Add(new ContentOperand(constant, 0), ref valid);
                        break;
                    }

                    if (TryAccept(token, valid, out info))
                    {
                        return true;
                    }

                    _count = 0;
                    valid = true;
                    break;

                case PdfTokenKind.Name:
                case PdfTokenKind.LiteralString:
                case PdfTokenKind.HexString:
                case PdfTokenKind.ArrayStart:
                case PdfTokenKind.DictionaryStart:
                    var parser = new PdfObjectParser(_data, _names, _guard, _limits);
                    parser.Seek(token.Start);
                    Add(new ContentOperand(parser.ReadObject(), 0), ref valid);
                    _lexer.Seek(parser.Position);
                    break;

                default:
                    // A closing bracket, a brace or a stray delimiter.
                    _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                    break;
            }
        }
    }

    /// <summary>Reports an operator that is skipped (PS3107).</summary>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="name">The operator, or the resource that it misses.</param>
    public static void ReportSkipped(LimitGuard guard, string name)
    {
        ArgumentNullException.ThrowIfNull(guard);
        guard.Aggregator?.Report(DiagnosticDescriptors.PdfOperatorSkipped, [new KeyValuePair<string, string>("name", name)]);
    }

    private static PdfObject? Constant(ReadOnlySpan<byte> word)
    {
        return word.SequenceEqual("true"u8) ? PdfBoolean.True
            : word.SequenceEqual("false"u8) ? PdfBoolean.False
            : word.SequenceEqual("null"u8) ? PdfNull.Instance
            : null;
    }

    private void Add(ContentOperand operand, ref bool valid)
    {
        if (_count == MaxOperands)
        {
            valid = false;
            return;
        }

        _operands[_count++] = operand;
    }

    private bool TryAccept(in PdfToken keyword, bool valid, out PdfOperatorInfo info)
    {
        ReadOnlySpan<byte> word = _lexer.GetContent(keyword);
        PdfOperatorInfo? found = Operators.Find(word);
        info = found!;
        if (found is null)
        {
            if (_compatibility == 0)
            {
                ReportSkipped(_guard, System.Text.Encoding.Latin1.GetString(word[..Math.Min(word.Length, MaxReportedName)]));
            }

            return false;
        }

        if (found.Operator == PdfOperator.InlineImage)
        {
            // The image has to be read in any case, or its data would be taken for content.
            Image = InlineImageParser.Read(_data, _lexer.Position, _names, _guard, _limits, out int end);
            _lexer.Seek(end);
        }

        if (!valid || !Matches(found.Operands))
        {
            ReportSkipped(_guard, found.Name);
            return false;
        }

        if (found.Operator == PdfOperator.BeginCompatibility)
        {
            _compatibility++;
        }
        else if (found.Operator == PdfOperator.EndCompatibility && _compatibility > 0)
        {
            _compatibility--;
        }

        return true;
    }

    private readonly bool Matches(string signature)
    {
        ReadOnlySpan<ContentOperand> operands = Operands;
        if (signature is "+" or "*")
        {
            if (signature == "*" && operands.Length > 0 && operands[^1].Value is PdfName)
            {
                operands = operands[..^1];
            }
            else if (operands.IsEmpty)
            {
                return false;
            }

            foreach (ContentOperand operand in operands)
            {
                if (!operand.IsNumber)
                {
                    return false;
                }
            }

            return true;
        }

        if (operands.Length != signature.Length)
        {
            return false;
        }

        for (int i = 0; i < signature.Length; i++)
        {
            PdfObject? value = operands[i].Value;
            bool matches = signature[i] switch
            {
                'n' => value is null,
                'N' => value is PdfName,
                's' => value is PdfString,
                'a' => value is PdfArray,
                _ => value is PdfName or PdfDictionary,
            };
            if (!matches)
            {
                return false;
            }
        }

        return true;
    }
}
