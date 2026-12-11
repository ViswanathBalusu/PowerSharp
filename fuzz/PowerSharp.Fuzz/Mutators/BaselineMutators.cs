// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The mutators the engine uses when a campaign names none: a few generic byte mutators and the text mutators for <see cref="FuzzInputFormat.Text"/>
/// and <see cref="FuzzInputFormat.Xml"/> targets. T36.06.04 to T36.06.06 add the full byte set (splice, interesting integers) and the
/// structure-aware mutators of FR-TST-212 for ZIP, XML, CFB, records, images and fonts.
/// </summary>
public static class BaselineMutators
{
    /// <summary>Gets every baseline mutator, in a fixed order (the order is part of what a seed reproduces).</summary>
    public static IReadOnlyList<IMutator> All { get; } =
    [
        new FlipBit(),
        new SetByte(),
        new InsertBytes(),
        new EraseRange(),
        new DuplicateRange(),
        new InsertToken(),
        new ReplaceWithToken(),
        new InsertNumber(),
        new RepeatRange(),
        new InsertCharacter(),
    ];

    /// <summary>Replaces <paramref name="removeCount"/> bytes at <paramref name="position"/> with <paramref name="insert"/>, cut to the length limit.</summary>
    internal static byte[] Splice(ReadOnlySpan<byte> input, int position, int removeCount, ReadOnlySpan<byte> insert, int maxLength)
    {
        int length = Math.Min(input.Length - removeCount + insert.Length, maxLength);
        byte[] output = new byte[length];
        Span<byte> span = output;
        int written = 0;
        written += Copy(input[..position], span[written..]);
        written += Copy(insert, span[written..]);
        _ = Copy(input[(position + removeCount)..], span[written..]);
        return output;
    }

    private static int Copy(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        int count = Math.Min(source.Length, destination.Length);
        source[..count].CopyTo(destination);
        return count;
    }

    /// <summary>A position from 0 to the length inclusive (an insertion point).</summary>
    private static int InsertionPoint(ReadOnlySpan<byte> input, FuzzRandom random)
    {
        return random.Next(input.Length + 1);
    }

    /// <summary>Flips one bit.</summary>
    private sealed class FlipBit : ByteMutator
    {
        public override string Name => "flip-bit";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            if (input.IsEmpty)
            {
                return [(byte)context.Random.Next(256)];
            }

            byte[] output = input[..Math.Min(input.Length, context.MaxLength)].ToArray();
            int index = context.Random.Next(output.Length);
            output[index] ^= (byte)(1 << context.Random.Next(8));
            return output;
        }
    }

    /// <summary>Sets one byte to a random value or to a boundary value.</summary>
    private sealed class SetByte : ByteMutator
    {
        private static readonly byte[] s_interesting = [0x00, 0x01, 0x7F, 0x80, 0xFE, 0xFF];

        public override string Name => "set-byte";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            byte value = random.OneIn(2) ? s_interesting[random.Next(s_interesting.Length)] : (byte)random.Next(256);
            if (input.IsEmpty)
            {
                return [value];
            }

            byte[] output = input[..Math.Min(input.Length, context.MaxLength)].ToArray();
            output[random.Next(output.Length)] = value;
            return output;
        }
    }

    /// <summary>Inserts one to eight random bytes, or a run of one repeated byte.</summary>
    private sealed class InsertBytes : ByteMutator
    {
        public override string Name => "insert-bytes";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            Span<byte> insert = stackalloc byte[1 + random.Next(8)];
            if (random.OneIn(2))
            {
                insert.Fill((byte)random.Next(256));
            }
            else
            {
                random.NextBytes(insert);
            }

            return Splice(input, InsertionPoint(input, random), 0, insert, context.MaxLength);
        }
    }

    /// <summary>Removes a range of one to sixteen bytes.</summary>
    private sealed class EraseRange : ByteMutator
    {
        public override string Name => "erase-range";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            if (input.IsEmpty)
            {
                return [];
            }

            FuzzRandom random = context.Random;
            int count = 1 + random.Next(Math.Min(input.Length, 16));
            int position = random.Next(input.Length - count + 1);
            return Splice(input, position, count, [], context.MaxLength);
        }
    }

    /// <summary>Copies a range of one to thirty-two bytes to another position.</summary>
    private sealed class DuplicateRange : ByteMutator
    {
        public override string Name => "duplicate-range";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            if (input.IsEmpty)
            {
                return [];
            }

            FuzzRandom random = context.Random;
            int count = 1 + random.Next(Math.Min(input.Length, 32));
            int source = random.Next(input.Length - count + 1);
            byte[] copy = input.Slice(source, count).ToArray();
            return Splice(input, InsertionPoint(input, random), 0, copy, context.MaxLength);
        }
    }

    /// <summary>Inserts a token of the target's grammar.</summary>
    private sealed class InsertToken : TextMutator
    {
        public override string Name => "insert-token";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            return Splice(input, InsertionPoint(input, context.Random), 0, PickToken(context), context.MaxLength);
        }
    }

    /// <summary>Replaces one to four bytes with a token of the target's grammar.</summary>
    private sealed class ReplaceWithToken : TextMutator
    {
        public override string Name => "replace-with-token";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            byte[] token = PickToken(context);
            if (input.IsEmpty)
            {
                return Splice(input, 0, 0, token, context.MaxLength);
            }

            int count = 1 + random.Next(Math.Min(input.Length, 4));
            int position = random.Next(input.Length - count + 1);
            return Splice(input, position, count, token, context.MaxLength);
        }
    }

    /// <summary>Inserts a number at a boundary of the integer and floating-point types, or a malformed number.</summary>
    private sealed class InsertNumber : TextMutator
    {
        private static readonly byte[][] s_numbers =
        [
            .. new[]
            {
                "0", "-0", "1", "-1", "00", "0.5", ".5", "5.", "1e3", "1e309", "-1e309", "1e-400", "NaN", "Infinity", "-", "+", "0x10",
                "127", "128", "255", "256", "32767", "32768", "65535", "65536", "2147483647", "2147483648", "-2147483648", "-2147483649",
                "4294967295", "4294967296", "9223372036854775807", "9223372036854775808", "18446744073709551616",
                "99999999999999999999999999999999", "21600000", "-5400000", "1099511627776",
            }.Select(static text => Encoding.UTF8.GetBytes(text)),
        ];

        public override string Name => "insert-number";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            return Splice(input, InsertionPoint(input, random), 0, s_numbers[random.Next(s_numbers.Length)], context.MaxLength);
        }
    }

    /// <summary>Repeats a range of one to eight bytes up to a few hundred times: long runs and deep nesting.</summary>
    private sealed class RepeatRange : TextMutator
    {
        public override string Name => "repeat-range";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            byte[] unit = input.IsEmpty ? PickToken(context) : RangeOf(input, random);
            if (unit.Length == 0)
            {
                return input.ToArray();
            }

            int repeats = 2 + random.Next(random.OneIn(4) ? 512 : 32);
            int length = Math.Min(unit.Length * repeats, context.MaxLength);
            byte[] run = new byte[length];
            for (int i = 0; i < length; i++)
            {
                run[i] = unit[i % unit.Length];
            }

            return Splice(input, InsertionPoint(input, random), 0, run, context.MaxLength);
        }

        private static byte[] RangeOf(ReadOnlySpan<byte> input, FuzzRandom random)
        {
            int count = 1 + random.Next(Math.Min(input.Length, 8));
            return input.Slice(random.Next(input.Length - count + 1), count).ToArray();
        }
    }

    /// <summary>Inserts a character that parsers of text get wrong: line ends, white space of other kinds, controls and multi-byte characters.</summary>
    private sealed class InsertCharacter : TextMutator
    {
        private static readonly byte[][] s_characters =
        [
            .. new[]
            {
                0x0A, 0x0D, 0x09, 0x20, 0x00, 0x0B, 0x0C, 0x1F, 0x7F, 0x85, 0xA0, 0x2028, 0x200B, 0xFEFF, 0xFFFD, 0xE9, 0x0301, 0x1F600,
                '\\', '"', '\'', '&', '<', '>', '{', '}', '[', ']', '(', ')',
            }.Select(static codePoint => Encoding.UTF8.GetBytes(char.ConvertFromUtf32(codePoint))),
            [0x0D, 0x0A],
            [0xC0, 0x80],
            [0xED, 0xA0, 0x80],
            [0xFF],
        ];

        public override string Name => "insert-character";

        public override byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            FuzzRandom random = context.Random;
            return Splice(input, InsertionPoint(input, random), 0, s_characters[random.Next(s_characters.Length)], context.MaxLength);
        }
    }

    /// <summary>A generic byte mutator.</summary>
    private abstract class ByteMutator : IMutator
    {
        public abstract string Name { get; }

        public MutatorKind Kind => MutatorKind.Byte;

        public bool AppliesTo(FuzzInputFormat format)
        {
            return true;
        }

        public abstract byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context);
    }

    /// <summary>A mutator for formats that are text: <see cref="FuzzInputFormat.Text"/> and <see cref="FuzzInputFormat.Xml"/> until the XML mutator of T36.06.05 exists.</summary>
    private abstract class TextMutator : IMutator
    {
        private static readonly byte[][] s_fallbackTokens = [.. "()[]{}<>/\\:;,.|#*_-+=\"'".Select(static c => new[] { (byte)c })];

        public abstract string Name { get; }

        public MutatorKind Kind => MutatorKind.Structure;

        public bool AppliesTo(FuzzInputFormat format)
        {
            return format is FuzzInputFormat.Text or FuzzInputFormat.Xml;
        }

        public abstract byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context);

        /// <summary>A token of the target's dictionary, or a punctuation character when it has none.</summary>
        protected static byte[] PickToken(MutationContext context)
        {
            IReadOnlyList<byte[]> tokens = context.Dictionary.Count > 0 ? context.Dictionary : s_fallbackTokens;
            return tokens[context.Random.Next(tokens.Count)];
        }
    }
}
