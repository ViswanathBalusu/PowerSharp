// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// A CFF DICT (Adobe Technical Note #5176, section 4 "DICT Data"): operands followed by their operator, used by the Top DICT, the
/// Font DICTs of a CID-keyed font and the Private DICTs (chapter 12 FR-LYT-013).
/// </summary>
/// <remarks>
/// <para>
/// Operands are integers (one to five bytes) or real numbers (BCD nibbles); both are kept as <see cref="double"/>, which holds every
/// integer of a DICT exactly. A real is read with the invariant culture and is therefore the same on every platform. An operator is a
/// byte from 0 to 21, or 12 followed by a second byte; the two-byte operators are numbered <c>0x0C00 + second byte</c>.
/// </para>
/// <para>
/// At most <see cref="MaxOperands"/> operands may precede an operator. A reserved byte, a truncated number, too many operands or
/// operands without an operator at the end make the DICT malformed: <see cref="TryParse"/> fails and the caller reports PS1202 or
/// PS1201. When an operator appears twice the last occurrence wins. The object is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class CffDict
{
    /// <summary>The most operands an operator may have (TN5176, Appendix B).</summary>
    public const int MaxOperands = 48;

    /// <summary>The first two-byte operator: escape byte 12 followed by 0.</summary>
    public const int Escape = 0x0C00;

    // Top DICT operators.
    public const int Version = 0;
    public const int Notice = 1;
    public const int FullName = 2;
    public const int FamilyName = 3;
    public const int Weight = 4;
    public const int FontBBox = 5;
    public const int UniqueId = 13;
    public const int Xuid = 14;
    public const int Charset = 15;
    public const int Encoding = 16;
    public const int CharStrings = 17;
    public const int Private = 18;
    public const int Copyright = Escape + 0;
    public const int IsFixedPitch = Escape + 1;
    public const int ItalicAngle = Escape + 2;
    public const int UnderlinePosition = Escape + 3;
    public const int UnderlineThickness = Escape + 4;
    public const int PaintType = Escape + 5;
    public const int CharstringType = Escape + 6;
    public const int FontMatrix = Escape + 7;
    public const int StrokeWidth = Escape + 8;
    public const int SyntheticBase = Escape + 20;
    public const int PostScript = Escape + 21;
    public const int BaseFontName = Escape + 22;
    public const int BaseFontBlend = Escape + 23;
    public const int Ros = Escape + 30;
    public const int CidFontVersion = Escape + 31;
    public const int CidFontRevision = Escape + 32;
    public const int CidFontType = Escape + 33;
    public const int CidCount = Escape + 34;
    public const int UidBase = Escape + 35;
    public const int FdArray = Escape + 36;
    public const int FdSelect = Escape + 37;
    public const int FontName = Escape + 38;

    // Private DICT operators.
    public const int BlueValues = 6;
    public const int OtherBlues = 7;
    public const int FamilyBlues = 8;
    public const int FamilyOtherBlues = 9;
    public const int StdHW = 10;
    public const int StdVW = 11;
    public const int Subrs = 19;
    public const int DefaultWidthX = 20;
    public const int NominalWidthX = 21;
    public const int BlueScale = Escape + 9;
    public const int BlueShift = Escape + 10;
    public const int BlueFuzz = Escape + 11;
    public const int StemSnapH = Escape + 12;
    public const int StemSnapV = Escape + 13;
    public const int ForceBold = Escape + 14;
    public const int LanguageGroup = Escape + 17;
    public const int ExpansionFactor = Escape + 18;
    public const int InitialRandomSeed = Escape + 19;

    // CFF2 operators (OpenType 1.9.1, "CFF2"): vsindex and blend in a Private DICT, VariationStore in the Top DICT.
    public const int VsIndex = 22;
    public const int Blend = 23;
    public const int VariationStore = 24;

    /// <summary>The most operands an operator of a <c>CFF2</c> DICT may have: the <c>CFF2</c> operand stack limit.</summary>
    public const int MaxCff2Operands = 513;

    private const int MaxRealLength = 64;

    private readonly double[] _operands;
    private readonly Entry[] _entries;

    private CffDict(double[] operands, Entry[] entries)
    {
        _operands = operands;
        _entries = entries;
    }

    /// <summary>Gets an empty DICT, in which every value takes its default.</summary>
    public static CffDict Empty { get; } = new([], []);

    /// <summary>Gets the number of operator entries, duplicates included.</summary>
    public int EntryCount => _entries.Length;

    /// <summary>Parses the bytes of a DICT.</summary>
    /// <param name="data">The DICT bytes.</param>
    /// <param name="dict">The DICT, or <see cref="Empty"/> when it is malformed.</param>
    /// <param name="fault">What is wrong, in one sentence, with the offset of the fault in <paramref name="faultOffset"/>; or <see langword="null"/>.</param>
    /// <param name="faultOffset">The offset of the fault in <paramref name="data"/>.</param>
    /// <returns><see langword="true"/> when the DICT is well formed.</returns>
    public static bool TryParse(ReadOnlySpan<byte> data, out CffDict dict, out string? fault, out int faultOffset)
    {
        return TryParseDict(data, cff2: false, null, out dict, out fault, out faultOffset);
    }

    /// <summary>
    /// Parses the bytes of a <c>CFF2</c> DICT (OpenType 1.9.1, "CFF2", "DICT Data"): operators up to 24, among them <c>vsindex</c> (22),
    /// <c>blend</c> (23) and <c>VariationStore</c> (24), and up to <see cref="MaxCff2Operands"/> operands.
    /// </summary>
    /// <remarks>
    /// <c>vsindex</c> is kept as an entry and selects the item variation data of the <c>blend</c> operators after it (0 before it).
    /// <c>blend</c> is applied at the default instance: its <c>n</c> default values stay on the operand stack for the next operator and its
    /// deltas are dropped, so the DICT holds the values of the default instance (hint values do not vary in outlines). A <c>blend</c> needs
    /// the region count of its item variation data, from <paramref name="regions"/>; without the store, with a <c>vsindex</c> the store does
    /// not have, or with too few operands, the DICT is malformed.
    /// </remarks>
    /// <param name="data">The DICT bytes.</param>
    /// <param name="regions">The item variation store of the font, or <see langword="null"/> when it has none (the Top DICT is parsed before the store is known).</param>
    /// <param name="dict">The DICT, or <see cref="Empty"/> when it is malformed.</param>
    /// <param name="fault">What is wrong, in one sentence, with the offset of the fault in <paramref name="faultOffset"/>; or <see langword="null"/>.</param>
    /// <param name="faultOffset">The offset of the fault in <paramref name="data"/>.</param>
    /// <returns><see langword="true"/> when the DICT is well formed.</returns>
    public static bool TryParseCff2(ReadOnlySpan<byte> data, ItemVariationStore? regions, out CffDict dict, out string? fault, out int faultOffset)
    {
        return TryParseDict(data, cff2: true, regions, out dict, out fault, out faultOffset);
    }

    private static bool TryParseDict(ReadOnlySpan<byte> data, bool cff2, ItemVariationStore? regions, out CffDict dict, out string? fault, out int faultOffset)
    {
        dict = Empty;
        faultOffset = 0;
        var operands = new List<double>();
        var entries = new List<Entry>();
        int pending = 0;
        int position = 0;
        int lastOperator = cff2 ? VariationStore : 21;
        int maxOperands = cff2 ? MaxCff2Operands : MaxOperands;
        int vsindex = 0;
        while (position < data.Length)
        {
            int start = position;
            byte b0 = data[position++];
            if (b0 <= lastOperator)
            {
                int op = b0;
                if (b0 == 12)
                {
                    if (position >= data.Length)
                    {
                        fault = "A two-byte DICT operator is cut off.";
                        faultOffset = start;
                        return false;
                    }

                    op = Escape + data[position++];
                }

                if (cff2 && op == Blend)
                {
                    fault = ApplyBlendAtDefault(operands, ref pending, regions, vsindex);
                    if (fault is not null)
                    {
                        faultOffset = start;
                        return false;
                    }

                    continue;
                }

                if (cff2 && op == VsIndex)
                {
                    vsindex = pending > 0 && operands[^1] is >= 0 and <= ushort.MaxValue ? (int)operands[^1] : -1;
                }

                entries.Add(new Entry(op, operands.Count - pending, pending));
                pending = 0;
                continue;
            }

            if (pending == maxOperands)
            {
                fault = cff2 ? "A DICT operator has more than 513 operands." : "A DICT operator has more than 48 operands.";
                faultOffset = start;
                return false;
            }

            double value;
            if (b0 is >= 32 and <= 246)
            {
                value = b0 - 139;
            }
            else if (b0 is >= 247 and <= 254)
            {
                if (position >= data.Length)
                {
                    fault = "A DICT number is cut off.";
                    faultOffset = start;
                    return false;
                }

                int b1 = data[position++];
                value = b0 <= 250 ? ((b0 - 247) * 256) + b1 + 108 : -((b0 - 251) * 256) - b1 - 108;
            }
            else if (b0 == 28)
            {
                if (data.Length - position < 2)
                {
                    fault = "A DICT number is cut off.";
                    faultOffset = start;
                    return false;
                }

                value = unchecked((short)((data[position] << 8) | data[position + 1]));
                position += 2;
            }
            else if (b0 == 29)
            {
                if (data.Length - position < 4)
                {
                    fault = "A DICT number is cut off.";
                    faultOffset = start;
                    return false;
                }

                value = unchecked((data[position] << 24) | (data[position + 1] << 16) | (data[position + 2] << 8) | data[position + 3]);
                position += 4;
            }
            else if (b0 == 30)
            {
                if (!TryReadReal(data, ref position, out value))
                {
                    fault = "A DICT real number is malformed or cut off.";
                    faultOffset = start;
                    return false;
                }
            }
            else
            {
                fault = "A DICT uses a reserved byte.";
                faultOffset = start;
                return false;
            }

            operands.Add(value);
            pending++;
        }

        if (pending > 0)
        {
            fault = "The DICT ends with operands that have no operator.";
            faultOffset = data.Length;
            return false;
        }

        dict = new CffDict([.. operands], [.. entries]);
        fault = null;
        return true;
    }

    /// <summary>Tells whether the DICT has an operator.</summary>
    /// <param name="op">The operator.</param>
    /// <returns><see langword="true"/> when the operator is present.</returns>
    public bool Contains(int op)
    {
        return FindLast(op) >= 0;
    }

    /// <summary>Gets the operands of the last occurrence of an operator.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="operands">The operands; empty when the operator is absent.</param>
    /// <returns><see langword="true"/> when the operator is present.</returns>
    public bool TryGet(int op, out ReadOnlySpan<double> operands)
    {
        int found = FindLast(op);
        if (found < 0)
        {
            operands = default;
            return false;
        }

        Entry entry = _entries[found];
        operands = _operands.AsSpan(entry.Start, entry.Count);
        return true;
    }

    /// <summary>Gets the single number of an operator.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="defaultValue">The value when the operator is absent or has no operand.</param>
    /// <returns>The last operand of the operator, or <paramref name="defaultValue"/>.</returns>
    public double GetNumber(int op, double defaultValue)
    {
        return TryGet(op, out ReadOnlySpan<double> operands) && operands.Length > 0 ? operands[^1] : defaultValue;
    }

    /// <summary>Gets the single integer of an operator, such as an offset or a SID.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="defaultValue">The value when the operator is absent, has no operand or its operand is not an integer in the range of <see cref="int"/>.</param>
    /// <returns>The integer.</returns>
    public int GetInteger(int op, int defaultValue)
    {
        double value = GetNumber(op, defaultValue);
        return value is >= int.MinValue and <= int.MaxValue && value == Math.Floor(value) ? (int)value : defaultValue;
    }

    /// <summary>Gets the operands of an operator that takes a fixed number of numbers, such as <c>FontMatrix</c> or <c>Private</c>.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="count">The number of operands the operator takes.</param>
    /// <param name="values">The operands, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the operator is present with exactly <paramref name="count"/> operands.</returns>
    public bool TryGetArray(int op, int count, out double[]? values)
    {
        if (TryGet(op, out ReadOnlySpan<double> operands) && operands.Length == count)
        {
            values = operands.ToArray();
            return true;
        }

        values = null;
        return false;
    }

    /// <summary>Gets the operator of an entry, in the order of the DICT (for writers that copy a DICT).</summary>
    /// <param name="entryIndex">The index of the entry, below <see cref="EntryCount"/>.</param>
    /// <returns>The operator.</returns>
    public int GetOperator(int entryIndex)
    {
        return _entries[entryIndex].Operator;
    }

    /// <summary>Gets the operands of an entry, in the order of the DICT.</summary>
    /// <param name="entryIndex">The index of the entry, below <see cref="EntryCount"/>.</param>
    /// <returns>The operands.</returns>
    public ReadOnlySpan<double> GetOperands(int entryIndex)
    {
        Entry entry = _entries[entryIndex];
        return _operands.AsSpan(entry.Start, entry.Count);
    }

    /// <summary>Tells whether an entry is the last one of its operator, the one that counts when an operator appears twice.</summary>
    /// <param name="entryIndex">The index of the entry, below <see cref="EntryCount"/>.</param>
    /// <returns><see langword="true"/> when no later entry has the same operator.</returns>
    public bool IsLastOfOperator(int entryIndex)
    {
        return FindLast(_entries[entryIndex].Operator) == entryIndex;
    }

    private int FindLast(int op)
    {
        for (int i = _entries.Length - 1; i >= 0; i--)
        {
            if (_entries[i].Operator == op)
            {
                return i;
            }
        }

        return -1;
    }

    // Replaces the operands of a DICT blend by its default values; returns the fault, or null.
    private static string? ApplyBlendAtDefault(List<double> operands, ref int pending, ItemVariationStore? regions, int vsindex)
    {
        if (pending < 1)
        {
            return "A DICT blend has no value count.";
        }

        int regionCount = regions is null || vsindex < 0 ? -1 : regions.GetRegionIndexCount(vsindex);
        if (regionCount < 0)
        {
            return "A DICT blend has no item variation data for its vsindex.";
        }

        double last = operands[^1];
        if (last is < 0 or > MaxCff2Operands || last != Math.Floor(last))
        {
            return "The value count of a DICT blend is not a whole number of operands.";
        }

        int count = (int)last;
        long needed = ((long)count * (regionCount + 1)) + 1;
        if (needed > pending)
        {
            return "A DICT blend has fewer operands than its values and regions need.";
        }

        int first = operands.Count - (int)needed;
        operands.RemoveRange(first + count, (int)needed - count);
        pending -= (int)needed - count;
        return null;
    }

    private static bool TryReadReal(ReadOnlySpan<byte> data, ref int position, out double value)
    {
        Span<char> text = stackalloc char[MaxRealLength];
        int length = 0;
        bool overflow = false;
        while (position < data.Length)
        {
            byte b = data[position++];
            for (int half = 0; half < 2; half++)
            {
                int nibble = half == 0 ? b >> 4 : b & 0x0F;
                if (nibble == 0x0F)
                {
                    value = 0;
                    if (overflow || length == 0)
                    {
                        return false;
                    }

                    return double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
                }

                if (nibble == 0x0D || length > MaxRealLength - 2)
                {
                    overflow |= length > MaxRealLength - 2;
                    if (nibble == 0x0D)
                    {
                        value = 0;
                        return false;
                    }

                    continue;
                }

                switch (nibble)
                {
                    case 0x0A:
                        text[length++] = '.';
                        break;
                    case 0x0B:
                        text[length++] = 'E';
                        break;
                    case 0x0C:
                        text[length++] = 'E';
                        text[length++] = '-';
                        break;
                    case 0x0E:
                        text[length++] = '-';
                        break;
                    default:
                        text[length++] = (char)('0' + nibble);
                        break;
                }
            }
        }

        value = 0;
        return false;
    }

    private readonly record struct Entry(int Operator, int Start, int Count);
}
