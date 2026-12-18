// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// The table that interns the names of one document (spec 31 FR-IMP-024): equal names, compared byte by byte after the <c>#xx</c> escapes are decoded,
/// are one <see cref="PdfName"/> object, so a document with a million <c>/Type</c> entries holds one array of four bytes.
/// </summary>
/// <remarks>
/// <para>
/// A lookup that finds an existing name allocates nothing: a name without escapes is looked up straight from the bytes of the lexer token, and a name with
/// escapes is decoded into a small stack buffer. A new name costs the object and its array. The table is per document, never static, so documents do not
/// share state and a name object is not kept alive by an earlier document. It is safe to use from several threads.
/// </para>
/// <para>
/// A name longer than <see cref="PdfImportLimits.MaxStringBytes"/> is cut to the limit and reported as PS3119 (the limit of strings applies to names, which
/// are byte strings too); a name that needed recovery (<c>#</c> without two digits, <c>#00</c>) is reported as PS3104. Both go to the aggregator of the
/// <see cref="LimitGuard"/> of the table.
/// </para>
/// </remarks>
internal sealed class PdfNameTable
{
    private const int StackBufferBytes = 256;

    private readonly object _lock = new();
    private readonly HashSet<PdfName> _names;
    private readonly HashSet<PdfName>.AlternateLookup<ReadOnlySpan<byte>> _lookup;
    private readonly PdfImportLimits _limits;
    private readonly LimitGuard? _guard;

    /// <summary>Initializes an empty table for one document.</summary>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="guard">The guard that checks <see cref="PdfImportLimits.MaxStringBytes"/> and whose aggregator receives PS3104, or <see langword="null"/> to cut silently.</param>
    public PdfNameTable(PdfImportLimits? limits = null, LimitGuard? guard = null)
    {
        _limits = limits ?? PdfImportLimits.Default;
        _guard = guard;
        _names = new HashSet<PdfName>(new NameComparer());
        _lookup = _names.GetAlternateLookup<ReadOnlySpan<byte>>();
    }

    /// <summary>Gets the number of distinct names in the table.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _names.Count;
            }
        }
    }

    /// <summary>Interns the name of a name token: decodes the <c>#xx</c> escapes of its content and returns the one object for those bytes.</summary>
    /// <param name="content">The content of a name token, the bytes after the solidus, as <see cref="PdfLexer.GetContent(in PdfToken)"/> returns them.</param>
    /// <returns>The interned name.</returns>
    public PdfName Intern(ReadOnlySpan<byte> content)
    {
        if (content.IndexOf((byte)'#') < 0)
        {
            return InternDecoded(content);
        }

        int length = PdfStringDecoder.DecodeName(content, default, out bool recovered);
        if (recovered)
        {
            _guard?.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        // The limit comes before any buffer; a decoded name that is over it is cut by the decoder, which writes no more than the buffer holds.
        length = ClampLength(length);
        if (length <= StackBufferBytes)
        {
            Span<byte> buffer = stackalloc byte[StackBufferBytes];
            PdfStringDecoder.DecodeName(content, buffer.Slice(0, length), out _);
            return Store(buffer.Slice(0, length));
        }

        byte[] decoded = new byte[length];
        PdfStringDecoder.DecodeName(content, decoded, out _);
        return Store(decoded);
    }

    /// <summary>Interns a name from its decoded bytes, for a name that does not come from a token (a name that the importer itself needs to look up).</summary>
    /// <param name="bytes">The decoded bytes of the name, without the solidus.</param>
    /// <returns>The interned name.</returns>
    public PdfName InternDecoded(ReadOnlySpan<byte> bytes)
    {
        return Store(bytes.Slice(0, ClampLength(bytes.Length)));
    }

    // Checks the length of a name against MaxStringBytes; PS3119 goes to the guard, and without a guard the name is cut without a report.
    private int ClampLength(int length)
    {
        if (_guard is { } guard)
        {
            if (guard.Check(_limits[PdfLimitKind.MaxStringBytes], length) == LimitDecision.WithinLimit)
            {
                return length;
            }
        }
        else if (length <= _limits.MaxStringBytes)
        {
            return length;
        }

        return (int)Math.Min(_limits.MaxStringBytes, length);
    }

    private PdfName Store(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            if (_lookup.TryGetValue(bytes, out PdfName? existing))
            {
                return existing;
            }

            var name = new PdfName(bytes.ToArray());
            _names.Add(name);
            return name;
        }
    }

    // Names are equal when their bytes are; the span form lets a lookup start from the bytes without making a name first.
    private sealed class NameComparer : IEqualityComparer<PdfName>, IAlternateEqualityComparer<ReadOnlySpan<byte>, PdfName>
    {
        public bool Equals(PdfName? x, PdfName? y)
        {
            return x is null ? y is null : x.Equals(y);
        }

        public int GetHashCode(PdfName obj)
        {
            return obj.GetHashCode();
        }

        public bool Equals(ReadOnlySpan<byte> alternate, PdfName other)
        {
            return other.Equals(alternate);
        }

        public int GetHashCode(ReadOnlySpan<byte> alternate)
        {
            return PdfName.HashOf(alternate);
        }

        public PdfName Create(ReadOnlySpan<byte> alternate)
        {
            return new PdfName(alternate.ToArray());
        }
    }
}
