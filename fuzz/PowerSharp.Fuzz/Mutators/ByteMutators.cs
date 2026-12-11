// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The generic byte mutators of FR-TST-212: flipping bits, inserting, deleting, splicing and swapping ranges, writing boundary integers
/// and adding small deltas to integers. They apply to every input format and are the fallback of the structure-aware mutators for input
/// that does not parse (<see cref="MutatorKind.Byte"/>: the engine applies them with a lower probability than the mutators of the
/// target's format).
/// </summary>
/// <remarks>
/// Every mutator is a deterministic function of its input and of the generator of the <see cref="MutationContext"/>, never changes the
/// input, and returns at most <see cref="MutationContext.MaxLength"/> bytes.
/// </remarks>
public static class ByteMutators
{
    /// <summary>Gets every generic byte mutator, in a fixed order (the order is part of what a seed reproduces).</summary>
    public static IReadOnlyList<IMutator> All { get; } =
    [
        new FlipBits(),
        new InterestingInteger(),
        new IntegerDelta(),
        new InsertBlock(),
        new DeleteBlock(),
        new SpliceRange(),
        new SwapRanges(),
        new Truncate(),
    ];

    /// <summary>Boundary values of integer fields: the edges of the signed and unsigned types, powers of two and their neighbours.</summary>
    internal static ReadOnlySpan<long> InterestingValues =>
    [
        0, 1, 2, 3, 4, 7, 8, 15, 16, 31, 32, 63, 64, 100, 127, 128, 129, 254, 255, 256, 257, 511, 512, 1000, 1023, 1024, 1025, 4095, 4096,
        32767, 32768, 32769, 65534, 65535, 65536, 65537, 1_000_000, 0x7FFFFF, 0x800000, 0xFFFFFF, 0x1000000, 21_600_000, 2_147_483_646,
        2_147_483_647, 2_147_483_648, 4_294_967_294, 4_294_967_295, 4_294_967_296, 0x7FFFFFFFFFFFFFF, long.MaxValue - 1, long.MaxValue,
        -1, -2, -3, -8, -128, -129, -255, -256, -32768, -32769, -65536, -2_147_483_648, -2_147_483_649, long.MinValue + 1, long.MinValue,
    ];

    /// <summary>Copies an input, cut to the length limit.</summary>
    internal static byte[] Copy(ReadOnlySpan<byte> input, int maxLength)
    {
        return input[..Math.Min(input.Length, maxLength)].ToArray();
    }

    /// <summary>Writes the low <paramref name="width"/> bytes of a value, in the byte order given.</summary>
    internal static void WriteInteger(Span<byte> destination, int width, ulong value, bool bigEndian)
    {
        for (int i = 0; i < width; i++)
        {
            int shift = 8 * (bigEndian ? width - 1 - i : i);
            destination[i] = (byte)(value >> shift);
        }
    }

    /// <summary>Reads an unsigned integer of <paramref name="width"/> bytes.</summary>
    internal static ulong ReadInteger(ReadOnlySpan<byte> source, int width, bool bigEndian)
    {
        return width switch
        {
            1 => source[0],
            2 => bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(source) : BinaryPrimitives.ReadUInt16LittleEndian(source),
            4 => bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(source) : BinaryPrimitives.ReadUInt32LittleEndian(source),
            _ => bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(source) : BinaryPrimitives.ReadUInt64LittleEndian(source),
        };
    }

    /// <summary>Picks 1, 2, 4 or 8, favouring the widths that fields of file formats have.</summary>
    internal static int PickWidth(FuzzRandom random)
    {
        return random.Next(8) switch
        {
            0 => 1,
            1 or 2 or 3 => 2,
            4 or 5 or 6 => 4,
            _ => 8,
        };
    }

    /// <summary>Replaces <paramref name="removeCount"/> bytes at <paramref name="position"/> with <paramref name="insert"/>, cut to the length limit.</summary>
    internal static byte[] Replace(ReadOnlySpan<byte> input, int position, int removeCount, ReadOnlySpan<byte> insert, int maxLength)
    {
        int length = Math.Min(input.Length - removeCount + insert.Length, maxLength);
        byte[] output = new byte[length];
        int written = 0;
        written += CopyTo(input[..position], output.AsSpan(written));
        written += CopyTo(insert, output.AsSpan(written));
        _ = CopyTo(input[(position + removeCount)..], output.AsSpan(written));
        return output;
    }

    private static int CopyTo(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        int count = Math.Min(source.Length, destination.Length);
        source[..count].CopyTo(destination);
        return count;
    }

    private abstract class Base : IMutator
    {
        public abstract string Name { get; }

        public MutatorKind Kind => MutatorKind.Byte;

        public bool AppliesTo(FuzzInputFormat format)
        {
            return true;
        }

        public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            if (input.IsEmpty)
            {
                return [(byte)context.Random.Next(256)];
            }

            return MutateNonEmpty(input[..Math.Min(input.Length, context.MaxLength)], context);
        }

        protected abstract byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context);
    }

    /// <summary>Flips one to eight bits, or inverts a whole byte.</summary>
    private sealed class FlipBits : Base
    {
        public override string Name => "byte-flip-bits";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            byte[] output = input.ToArray();
            if (random.OneIn(8))
            {
                output[random.Next(output.Length)] ^= 0xFF;
                return output;
            }

            int count = 1 + random.Next(random.OneIn(4) ? 8 : 2);
            for (int i = 0; i < count; i++)
            {
                output[random.Next(output.Length)] ^= (byte)(1 << random.Next(8));
            }

            return output;
        }
    }

    /// <summary>Overwrites one to eight bytes with a boundary integer, in either byte order.</summary>
    private sealed class InterestingInteger : Base
    {
        public override string Name => "byte-interesting-integer";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            int width = Math.Min(PickWidth(random), input.Length);
            while ((width & (width - 1)) != 0)
            {
                width--;
            }

            byte[] output = input.ToArray();
            int position = random.Next(output.Length - width + 1);
            ulong value = unchecked((ulong)InterestingValues[random.Next(InterestingValues.Length)]);
            WriteInteger(output.AsSpan(position), width, value, random.OneIn(2));
            return output;
        }
    }

    /// <summary>Adds or subtracts a small delta from an integer field at a random position, in either byte order.</summary>
    private sealed class IntegerDelta : Base
    {
        public override string Name => "byte-integer-delta";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            int width = Math.Min(PickWidth(random), input.Length);
            while ((width & (width - 1)) != 0)
            {
                width--;
            }

            bool bigEndian = random.OneIn(2);
            byte[] output = input.ToArray();
            int position = random.Next(output.Length - width + 1);
            ulong delta = (ulong)(1 + random.Next(35));
            ulong value = ReadInteger(output.AsSpan(position), width, bigEndian);
            value = unchecked(random.OneIn(2) ? value + delta : value - delta);
            WriteInteger(output.AsSpan(position), width, value, bigEndian);
            return output;
        }
    }

    /// <summary>Inserts a block of random bytes, of one repeated byte or of zeros.</summary>
    private sealed class InsertBlock : Base
    {
        public override string Name => "byte-insert-block";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            int length = 1 + random.Next(random.OneIn(8) ? 256 : 24);
            byte[] block = new byte[length];
            switch (random.Next(3))
            {
                case 0:
                    random.NextBytes(block);
                    break;
                case 1:
                    Array.Fill(block, (byte)random.Next(256));
                    break;
                default:
                    break;
            }

            return Replace(input, random.Next(input.Length + 1), 0, block, context.MaxLength);
        }
    }

    /// <summary>Deletes a block of up to a quarter of the input, at least one byte.</summary>
    private sealed class DeleteBlock : Base
    {
        public override string Name => "byte-delete-block";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            int count = 1 + random.Next(Math.Max(1, random.OneIn(4) ? input.Length / 4 : Math.Min(input.Length, 8)));
            count = Math.Min(count, input.Length);
            return Replace(input, random.Next(input.Length - count + 1), count, [], context.MaxLength);
        }
    }

    /// <summary>Copies a range of the input (or a token of the dictionary) over another position, or inserts it there.</summary>
    private sealed class SpliceRange : Base
    {
        public override string Name => "byte-splice";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            FuzzRandom random = context.Random;
            byte[] source;
            if (context.Dictionary.Count > 0 && random.OneIn(4))
            {
                source = context.Dictionary[random.Next(context.Dictionary.Count)];
            }
            else
            {
                int count = 1 + random.Next(Math.Min(input.Length, random.OneIn(4) ? 256 : 32));
                source = input.Slice(random.Next(input.Length - count + 1), count).ToArray();
            }

            int position = random.Next(input.Length + 1);
            int overwrite = random.OneIn(2) ? Math.Min(source.Length, input.Length - position) : 0;
            return Replace(input, position, overwrite, source, context.MaxLength);
        }
    }

    /// <summary>Exchanges two non-overlapping ranges.</summary>
    private sealed class SwapRanges : Base
    {
        public override string Name => "byte-swap-ranges";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            if (input.Length < 2)
            {
                return input.ToArray();
            }

            FuzzRandom random = context.Random;
            int count = 1 + random.Next(Math.Min(input.Length / 2, random.OneIn(4) ? 256 : 16));
            int first = random.Next(input.Length - 2 * count + 1);
            int second = first + count + random.Next(input.Length - first - 2 * count + 1);
            byte[] output = input.ToArray();
            input.Slice(second, count).CopyTo(output.AsSpan(first));
            input.Slice(first, count).CopyTo(output.AsSpan(second));
            return output;
        }
    }

    /// <summary>Cuts the input at a random position.</summary>
    private sealed class Truncate : Base
    {
        public override string Name => "byte-truncate";

        protected override byte[] MutateNonEmpty(ReadOnlySpan<byte> input, MutationContext context)
        {
            return input[..context.Random.Next(input.Length)].ToArray();
        }
    }
}
