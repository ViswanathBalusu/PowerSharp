// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>
/// Parses CMap files (Adobe Technical Note #5014, ISO 32000-2 sections 9.7.5.4 and 9.10.3; T31.12.01, FR-IMP-193): the codespace, CID, notdef and bf
/// sections, <c>usecmap</c>, <c>/CMapName</c> and <c>/WMode</c>. The PostScript around them is skipped, not run.
/// </summary>
/// <remarks>
/// The mappings are read as they come: the counts before the <c>begin</c> operators are not used, a mapping with a wrong operand is dropped and reported as
/// PS3104, and later mappings win over earlier ones. Mappings after <see cref="PdfImportLimits.MaxCMapRanges"/> are ignored (PS3119).
/// </remarks>
internal static class CMapParser
{
    private const int MaxCodeBytes = 4;

    // Technical Note #5014 allows 512 bytes for the target of a bfchar.
    private const int MaxTextBytes = 512;

    /// <summary>Parses a CMap.</summary>
    /// <param name="data">The decoded file.</param>
    /// <param name="guard">The limits, cancellation and reports of the import.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="findByName">Finds the CMap that <c>usecmap</c> names; <see langword="null"/> when there is none.</param>
    /// <param name="parent">The CMap that the <c>/UseCMap</c> entry of the stream gives; <c>usecmap</c> in the file is not followed then.</param>
    /// <param name="isVertical">The <c>/WMode</c> entry of the stream; the file decides when it is <see langword="null"/>.</param>
    /// <returns>The CMap; for data that is no CMap, one without mappings.</returns>
    public static CMap Parse(
        ReadOnlySpan<byte> data,
        LimitGuard guard,
        PdfImportLimits limits,
        Func<string, CMap?>? findByName = null,
        CMap? parent = null,
        bool? isVertical = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        var reader = new Reader(data, guard, limits);
        return reader.Run(findByName, parent, isVertical);
    }

    private ref struct Reader
    {
        private readonly LimitGuard _guard;
        private readonly PdfImportLimits _limits;
        private readonly List<CodespaceRange> _codespaces = [];
        private readonly RangeTable<uint>.Builder _cids = new();
        private readonly RangeTable<uint>.Builder _notdefs = new();
        private readonly RangeTable<CMapText>.Builder _texts = new();
        private PdfLexer _lexer;
        private bool _isFull;

        public Reader(ReadOnlySpan<byte> data, LimitGuard guard, PdfImportLimits limits)
        {
            _lexer = new PdfLexer(data);
            _guard = guard;
            _limits = limits;
        }

        private enum Section
        {
            Cid,
            Notdef,
            Text,
        }

        public CMap Run(Func<string, CMap?>? findByName, CMap? parent, bool? isVertical)
        {
            string? name = null;
            bool? fileIsVertical = null;
            CMap? used = parent;
            PdfToken previous = default;
            while (true)
            {
                PdfToken token = Next();
                if (token.Kind == PdfTokenKind.EndOfInput)
                {
                    break;
                }

                if (token.Kind == PdfTokenKind.Name)
                {
                    ReadOnlySpan<byte> key = _lexer.GetContent(token);
                    if (key.SequenceEqual("CMapName"u8) && _lexer.Peek() is { Kind: PdfTokenKind.Name } value)
                    {
                        name = Encoding.Latin1.GetString(_lexer.GetContent(value));
                        token = Next();
                    }
                    else if (key.SequenceEqual("WMode"u8) && _lexer.Peek() is { Kind: PdfTokenKind.Integer } mode)
                    {
                        fileIsVertical = mode.IntegerValue == 1;
                    }
                }
                else if (token.Kind == PdfTokenKind.Keyword)
                {
                    ReadOnlySpan<byte> keyword = _lexer.GetContent(token);
                    if (keyword.SequenceEqual("usecmap"u8))
                    {
                        if (previous.Kind == PdfTokenKind.Name && parent is null)
                        {
                            used = Use(Encoding.Latin1.GetString(_lexer.GetContent(previous)), findByName) ?? used;
                        }
                    }
                    else if (keyword.StartsWith("begin"u8))
                    {
                        ReadSection(keyword["begin"u8.Length..]);
                    }
                }

                previous = token;
            }

            return new CMap(name, isVertical ?? fileIsVertical ?? used?.IsVertical ?? false, used, _codespaces, _cids.Build(), _notdefs.Build(), _texts.Build());
        }

        private CMap? Use(string name, Func<string, CMap?>? findByName)
        {
            CMap? used = findByName?.Invoke(name);
            if (used is null || used.UseDepth >= CMap.MaxUseDepth)
            {
                Recovered();
                return null;
            }

            return used;
        }

        private PdfToken Next()
        {
            _guard.Tick();
            return _lexer.Next();
        }

        private readonly void Recovered()
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        private void ReadSection(scoped ReadOnlySpan<byte> kind)
        {
            if (kind.SequenceEqual("codespacerange"u8))
            {
                ReadCodespaces();
            }
            else if (kind.SequenceEqual("cidrange"u8))
            {
                ReadMappings(Section.Cid, isRange: true);
            }
            else if (kind.SequenceEqual("cidchar"u8))
            {
                ReadMappings(Section.Cid, isRange: false);
            }
            else if (kind.SequenceEqual("notdefrange"u8))
            {
                ReadMappings(Section.Notdef, isRange: true);
            }
            else if (kind.SequenceEqual("notdefchar"u8))
            {
                ReadMappings(Section.Notdef, isRange: false);
            }
            else if (kind.SequenceEqual("bfrange"u8))
            {
                ReadMappings(Section.Text, isRange: true);
            }
            else if (kind.SequenceEqual("bfchar"u8))
            {
                ReadMappings(Section.Text, isRange: false);
            }
        }

        // A section ends at its end operator, which may be missing: any keyword that is not an operand ends it.
        private static bool EndsSection(in PdfToken token)
        {
            return token.Kind is PdfTokenKind.EndOfInput or PdfTokenKind.Keyword;
        }

        private void ReadCodespaces()
        {
            while (_lexer.Peek() is var token && !EndsSection(token))
            {
                token = Next();
                if (!TryReadCode(token, out uint low, out int length))
                {
                    Recovered();
                    continue;
                }

                if (EndsSection(_lexer.Peek()))
                {
                    Recovered();
                    return;
                }

                if (!TryReadCode(Next(), out uint high, out int highLength) || highLength != length || _codespaces.Count >= CMap.MaxCodespaceRanges)
                {
                    Recovered();
                    continue;
                }

                _codespaces.Add(new CodespaceRange(length, low, high));
            }
        }

        private void ReadMappings(Section section, bool isRange)
        {
            while (_lexer.Peek() is var token && !EndsSection(token))
            {
                token = Next();
                if (!TryReadCode(token, out uint low, out int length))
                {
                    Recovered();
                    continue;
                }

                uint high = low;
                if (isRange)
                {
                    if (EndsSection(_lexer.Peek()))
                    {
                        Recovered();
                        return;
                    }

                    if (!TryReadCode(Next(), out high, out int highLength) || highLength != length || high < low)
                    {
                        // The target still belongs to this mapping.
                        Recovered();
                        SkipTarget();
                        continue;
                    }
                }

                if (EndsSection(_lexer.Peek()))
                {
                    Recovered();
                    return;
                }

                ReadTarget(section, low, high, length);
            }
        }

        private void ReadTarget(Section section, uint low, uint high, int length)
        {
            PdfToken target = Next();
            if (section != Section.Text)
            {
                if (target.Kind == PdfTokenKind.Integer && target.IntegerValue is >= 0 and <= ushort.MaxValue)
                {
                    if (CanAdd())
                    {
                        (section == Section.Cid ? _cids : _notdefs).Add(CMap.Key(low, length), CMap.Key(high, length), (uint)target.IntegerValue);
                    }
                }
                else
                {
                    Recovered();
                    SkipArray(target);
                }

                return;
            }

            if (target.Kind != PdfTokenKind.ArrayStart)
            {
                AddText(target, low, high, length);
                return;
            }

            // One target for each code of the range; the array may be too short or too long.
            ulong code = low;
            while (_lexer.Peek() is var item && !EndsSection(item))
            {
                item = Next();
                if (item.Kind == PdfTokenKind.ArrayEnd)
                {
                    return;
                }

                if (code <= high)
                {
                    AddText(item, (uint)code, (uint)code, length);
                }

                code++;
            }

            Recovered();
        }

        private void AddText(in PdfToken target, uint low, uint high, int length)
        {
            string? text = null;
            if (target.Kind == PdfTokenKind.HexString)
            {
                text = ReadText(target);
            }
            else if (target.Kind == PdfTokenKind.Name && low == high)
            {
                // A character name in the place of a string (Technical Note #5014, beginbfchar).
                text = GlyphNames.ToUnicode(Encoding.Latin1.GetString(_lexer.GetContent(target)));
            }

            if (text is null)
            {
                Recovered();
            }
            else if (CanAdd())
            {
                _texts.Add(CMap.Key(low, length), CMap.Key(high, length), CMapText.Create(text));
            }
        }

        // UTF-16BE; a string of one byte is that code point.
        private readonly string? ReadText(in PdfToken token)
        {
            Span<byte> bytes = stackalloc byte[MaxTextBytes];
            int count = PdfStringDecoder.DecodeHex(_lexer.GetContent(token), bytes, out _);
            if (count > MaxTextBytes || (count > 1 && count % 2 != 0))
            {
                return null;
            }

            return count == 1 ? ((char)bytes[0]).ToString() : ReadUtf16(bytes[..count]);
        }

        // The units are kept as they are, unpaired surrogates included, because the mapper decides about unusable targets.
        private static string ReadUtf16(ReadOnlySpan<byte> bytes)
        {
            Span<char> units = stackalloc char[MaxTextBytes / 2];
            for (int i = 0; i < bytes.Length / 2; i++)
            {
                units[i] = (char)((bytes[2 * i] << 8) | bytes[(2 * i) + 1]);
            }

            return new string(units[..(bytes.Length / 2)]);
        }

        private readonly bool TryReadCode(in PdfToken token, out uint value, out int length)
        {
            value = 0;
            length = 0;
            if (token.Kind != PdfTokenKind.HexString)
            {
                return false;
            }

            Span<byte> bytes = stackalloc byte[MaxCodeBytes];
            int count = PdfStringDecoder.DecodeHex(_lexer.GetContent(token), bytes, out _);
            if (count is 0 or > MaxCodeBytes)
            {
                return false;
            }

            foreach (byte part in bytes[..count])
            {
                value = (value << 8) | part;
            }

            length = count;
            return true;
        }

        private void SkipTarget()
        {
            if (!EndsSection(_lexer.Peek()))
            {
                SkipArray(Next());
            }
        }

        private void SkipArray(PdfToken token)
        {
            if (token.Kind != PdfTokenKind.ArrayStart)
            {
                return;
            }

            while (_lexer.Peek() is var item && !EndsSection(item))
            {
                if (Next().Kind == PdfTokenKind.ArrayEnd)
                {
                    return;
                }
            }
        }

        private bool CanAdd()
        {
            long count = (long)_cids.Count + _notdefs.Count + _texts.Count;
            if (_isFull || count < _limits.MaxCMapRanges)
            {
                return !_isFull;
            }

            _isFull = _guard.Check(_limits[PdfLimitKind.MaxCMapRanges], count + 1) != LimitDecision.WithinLimit;
            return !_isFull;
        }
    }
}
