// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>
/// The declared values of <see cref="RunProperties"/> in compact form (NFR-TXT-003): flags, enumerations and the lengths in whole 1/100 pt are packed
/// into two words, every other value takes one place of an array that holds only the values that are declared. A bag never changes: a <c>With</c> method
/// returns a new one, so that the journal of a transaction can keep the old one.
/// </summary>
internal readonly struct PropertyBag : IEquatable<PropertyBag>
{
    private const int EnumShift = 2 * 9;
    private const int SpacingOffset = 400_000;
    private const int ReferenceCount = 19;
    private const int PresentShift = 32;

    // Bits 0 to 17: two bits per flag (declared, value). Then 5 bits underline, 3 strike, 3 caps (value + 1, 0 when not declared). From bit 32 one bit per
    // reference value that is declared: 19 references, then the baseline and the smart tag id. _values holds them in the order of the bits.
    private readonly ulong _bits;

    // 20 bits size, 21 bits spacing, 20 bits kerning minimum size, each centipoints + 1, 0 when not declared.
    private readonly ulong _numbers;

    // Null, a FourValues for exactly four values, else an array.
    private readonly object? _values;

    private PropertyBag(ulong bits, ulong numbers, object? values)
    {
        _bits = bits;
        _numbers = numbers;
        _values = values;
    }

    internal Length? Size => Number(0, 20, 0);

    internal Length? Spacing => Number(20, 21, SpacingOffset);

    internal Length? KerningMinSize => Number(41, 20, 0);

    internal Ratio? Baseline => (Ratio?)Reference(ReferenceCount);

    internal uint? SmartTagId => (uint?)Reference(ReferenceCount + 1);

    internal TextUnderline? Underline => Bits(EnumShift, 5) is var v && v != 0 ? (TextUnderline)(v - 1) : null;

    internal TextStrike? Strike => Bits(EnumShift + 5, 3) is var v && v != 0 ? (TextStrike)(v - 1) : null;

    internal TextCaps? Caps => Bits(EnumShift + 8, 3) is var v && v != 0 ? (TextCaps)(v - 1) : null;

    internal bool? Bold => Flag(0);

    internal PropertyBag WithBold(bool? value)
    {
        return WithFlag(0, value);
    }

    internal bool? Italic => Flag(1);

    internal PropertyBag WithItalic(bool? value)
    {
        return WithFlag(1, value);
    }

    internal bool? Kumimoji => Flag(2);

    internal PropertyBag WithKumimoji(bool? value)
    {
        return WithFlag(2, value);
    }

    internal bool? NormalizeHeight => Flag(3);

    internal PropertyBag WithNormalizeHeight(bool? value)
    {
        return WithFlag(3, value);
    }

    internal bool? NoProof => Flag(4);

    internal PropertyBag WithNoProof(bool? value)
    {
        return WithFlag(4, value);
    }

    internal bool? Dirty => Flag(5);

    internal PropertyBag WithDirty(bool? value)
    {
        return WithFlag(5, value);
    }

    internal bool? SpellingError => Flag(6);

    internal PropertyBag WithSpellingError(bool? value)
    {
        return WithFlag(6, value);
    }

    internal bool? SmartTagClean => Flag(7);

    internal PropertyBag WithSmartTagClean(bool? value)
    {
        return WithFlag(7, value);
    }

    internal bool? RightToLeft => Flag(8);

    internal PropertyBag WithRightToLeft(bool? value)
    {
        return WithFlag(8, value);
    }

    internal string? Language => (string?)Reference(0);

    internal PropertyBag WithLanguage(string? value)
    {
        return WithReference(0, value);
    }

    internal string? AlternateLanguage => (string?)Reference(1);

    internal PropertyBag WithAlternateLanguage(string? value)
    {
        return WithReference(1, value);
    }

    internal TextFont? Latin => (TextFont?)Reference(2);

    internal PropertyBag WithLatin(TextFont? value)
    {
        return WithReference(2, value);
    }

    internal TextFont? EastAsian => (TextFont?)Reference(3);

    internal PropertyBag WithEastAsian(TextFont? value)
    {
        return WithReference(3, value);
    }

    internal TextFont? ComplexScript => (TextFont?)Reference(4);

    internal PropertyBag WithComplexScript(TextFont? value)
    {
        return WithReference(4, value);
    }

    internal TextFont? Symbol => (TextFont?)Reference(5);

    internal PropertyBag WithSymbol(TextFont? value)
    {
        return WithReference(5, value);
    }

    internal ColorSpec? Highlight => (ColorSpec?)Reference(6);

    internal PropertyBag WithHighlight(ColorSpec? value)
    {
        return WithReference(6, value);
    }

    internal Fill? Fill => (Fill?)Reference(7);

    internal PropertyBag WithFill(Fill? value)
    {
        return WithReference(7, value);
    }

    internal LineProperties? Outline => (LineProperties?)Reference(8);

    internal PropertyBag WithOutline(LineProperties? value)
    {
        return WithReference(8, value);
    }

    internal EffectProperties? Effects => (EffectProperties?)Reference(9);

    internal PropertyBag WithEffects(EffectProperties? value)
    {
        return WithReference(9, value);
    }

    internal UnderlineLine? UnderlineLine => (UnderlineLine?)Reference(10);

    internal PropertyBag WithUnderlineLine(UnderlineLine? value)
    {
        return WithReference(10, value);
    }

    internal UnderlineFill? UnderlineFill => (UnderlineFill?)Reference(11);

    internal PropertyBag WithUnderlineFill(UnderlineFill? value)
    {
        return WithReference(11, value);
    }

    internal Hyperlink? ClickHyperlink => (Hyperlink?)Reference(12);

    internal PropertyBag WithClickHyperlink(Hyperlink? value)
    {
        return WithReference(12, value);
    }

    internal Hyperlink? HoverHyperlink => (Hyperlink?)Reference(13);

    internal PropertyBag WithHoverHyperlink(Hyperlink? value)
    {
        return WithReference(13, value);
    }

    internal string? Bookmark => (string?)Reference(14);

    internal PropertyBag WithBookmark(string? value)
    {
        return WithReference(14, value);
    }

    internal string? UnderlineRawToken => (string?)Reference(15);

    internal PropertyBag WithUnderlineRawToken(string? value)
    {
        return WithReference(15, value);
    }

    internal string? StrikeRawToken => (string?)Reference(16);

    internal PropertyBag WithStrikeRawToken(string? value)
    {
        return WithReference(16, value);
    }

    internal string? CapsRawToken => (string?)Reference(17);

    internal PropertyBag WithCapsRawToken(string? value)
    {
        return WithReference(17, value);
    }

    internal RunFormattingDetails? FormattingDetails => (RunFormattingDetails?)Reference(18);

    internal PropertyBag WithFormattingDetails(RunFormattingDetails? value)
    {
        return WithReference(18, value);
    }

    internal PropertyBag WithSize(Length? value)
    {
        return WithNumber(0, 20, 0, value);
    }

    internal PropertyBag WithSpacing(Length? value)
    {
        return WithNumber(20, 21, SpacingOffset, value);
    }

    internal PropertyBag WithKerningMinSize(Length? value)
    {
        return WithNumber(41, 20, 0, value);
    }

    internal PropertyBag WithBaseline(Ratio? value)
    {
        return WithReference(ReferenceCount, value);
    }

    internal PropertyBag WithSmartTagId(uint? value)
    {
        return WithReference(ReferenceCount + 1, value);
    }

    internal PropertyBag WithUnderline(TextUnderline? value)
    {
        return WithBits(EnumShift, 5, value is { } v ? (ulong)v + 1 : 0);
    }

    internal PropertyBag WithStrike(TextStrike? value)
    {
        return WithBits(EnumShift + 5, 3, value is { } v ? (ulong)v + 1 : 0);
    }

    internal PropertyBag WithCaps(TextCaps? value)
    {
        return WithBits(EnumShift + 8, 3, value is { } v ? (ulong)v + 1 : 0);
    }

    /// <inheritdoc/>
    public bool Equals(PropertyBag other)
    {
        if (_bits != other._bits || _numbers != other._numbers)
        {
            return false;
        }

        // Equal bits declare the same values, so both have as many.
        ReadOnlySpan<object> values = GetValues();
        ReadOnlySpan<object> others = other.GetValues();
        for (int i = 0; i < values.Length; i++)
        {
            if (!values[i].Equals(others[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is PropertyBag other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_bits, _numbers);
    }

    private ReadOnlySpan<object> GetValues()
    {
        return _values is FourValues four ? four.Items : (object[]?)_values;
    }

    private ulong Bits(int shift, int width)
    {
        return (_bits >> shift) & ((1UL << width) - 1);
    }

    private PropertyBag WithBits(int shift, int width, ulong field)
    {
        return new((_bits & ~(((1UL << width) - 1) << shift)) | (field << shift), _numbers, _values);
    }

    private bool? Flag(int index)
    {
        return Bits(2 * index, 2) switch { 0 => null, 1 => false, _ => true };
    }

    private PropertyBag WithFlag(int index, bool? value)
    {
        return WithBits(2 * index, 2, value switch { null => 0UL, false => 1UL, true => 3UL });
    }

    // Every length that a setter or a reader stores is a whole number of 1/100 pt within the ranges of FR-TXT-081 and FR-TXT-083.
    private Length? Number(int shift, int width, int offset)
    {
        long field = (long)((_numbers >> shift) & ((1UL << width) - 1));
        return field == 0 ? null : Length.FromCentipoints(field - 1 - offset);
    }

    private PropertyBag WithNumber(int shift, int width, int offset, Length? value)
    {
        ulong field = value is { } length ? (ulong)(length.ToCentipoints() + offset + 1) : 0;
        ulong mask = ((1UL << width) - 1) << shift;
        return new(_bits, (_numbers & ~mask) | ((field << shift) & mask), _values);
    }

    private int IndexOf(int slot)
    {
        return BitOperations.PopCount((_bits >> PresentShift) & ((1UL << slot) - 1));
    }

    private object? Reference(int slot)
    {
        return (_bits & (1UL << (PresentShift + slot))) == 0 ? null : GetValues()[IndexOf(slot)];
    }

    private PropertyBag WithReference(int slot, object? value)
    {
        ulong bit = 1UL << (PresentShift + slot);
        bool present = (_bits & bit) != 0;
        if (!present && value is null)
        {
            return this;
        }

        int index = IndexOf(slot);
        ReadOnlySpan<object> old = GetValues();
        int next = old.Length + (value is null ? -1 : present ? 0 : 1);
        object? values = null;
        Span<object> items = default;
        if (next == FourValues.Count)
        {
            var four = new FourValues();
            values = four;
            items = four.Items;
        }
        else if (next != 0)
        {
            object[] array = new object[next];
            values = array;
            items = array;
        }

        if (next != 0)
        {
            old[..index].CopyTo(items);
            old[(index + (present ? 1 : 0))..].CopyTo(items[(index + (value is null ? 0 : 1))..]);
            if (value is not null)
            {
                items[index] = value;
            }
        }

        return new(value is null ? _bits & ~bit : _bits | bit, _numbers, values);
    }

    // Four values without the length that an array stores: 48 bytes for 56, which keeps properties with four such values under the 120 bytes of
    // NFR-TXT-003 (112 for 120).
    private sealed class FourValues
    {
        internal const int Count = 4;

        private Slots _slots;

        internal Span<object> Items => _slots;

        [InlineArray(Count)]
        private struct Slots
        {
            private object _first;
        }
    }
}
