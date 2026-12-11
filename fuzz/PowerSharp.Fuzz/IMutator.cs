// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Fuzz;

/// <summary>The two families of mutators of spec 36 section 6.7.</summary>
public enum MutatorKind
{
    /// <summary>A mutator that knows the structure of an input format (FR-TST-212); the engine prefers these for a target of that format.</summary>
    Structure,

    /// <summary>A generic byte mutator, applied to every format with a lower probability.</summary>
    Byte,
}

/// <summary>
/// A mutator: turns one input into a new one. Mutators are deterministic functions of the input and of the random generator of
/// <see cref="MutationContext"/>, so a campaign is repeatable from its seed.
/// </summary>
public interface IMutator
{
    /// <summary>Gets the name of the mutator, for reports.</summary>
    string Name { get; }

    /// <summary>Gets the family of the mutator.</summary>
    MutatorKind Kind { get; }

    /// <summary>Gets whether the mutator understands a format. Byte mutators answer <see langword="true"/> for every format.</summary>
    /// <param name="format">The input format of the target.</param>
    /// <returns><see langword="true"/> when the mutator may be applied to inputs of <paramref name="format"/>.</returns>
    bool AppliesTo(FuzzInputFormat format);

    /// <summary>Creates a mutated copy of an input.</summary>
    /// <param name="input">The input; never changed.</param>
    /// <param name="context">The random generator, the length limit and the dictionary of the target.</param>
    /// <returns>The new input, at most <see cref="MutationContext.MaxLength"/> bytes long. It may equal the input when the mutation does not apply.</returns>
    byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context);
}

/// <summary>What a mutator may use besides the input.</summary>
public sealed class MutationContext
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="random">The random generator of the campaign.</param>
    /// <param name="maxLength">The longest input the engine runs; at least 1.</param>
    /// <param name="dictionary">The tokens of the target's grammar, as UTF-8 bytes.</param>
    public MutationContext(FuzzRandom random, int maxLength, IReadOnlyList<byte[]> dictionary)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
        ArgumentNullException.ThrowIfNull(dictionary);
        Random = random;
        MaxLength = maxLength;
        Dictionary = dictionary;
    }

    /// <summary>Gets the random generator of the campaign.</summary>
    public FuzzRandom Random { get; }

    /// <summary>Gets the longest input the engine runs.</summary>
    public int MaxLength { get; }

    /// <summary>Gets the tokens of the target's grammar as UTF-8 bytes (<see cref="IFuzzTarget.Dictionary"/>).</summary>
    public IReadOnlyList<byte[]> Dictionary { get; }
}

/// <summary>
/// The random generator of the fuzzer: xoshiro256** seeded through SplitMix64. Unlike <see cref="Random"/>, whose algorithm the runtime
/// may change, this sequence is fixed, so a seed reproduces a campaign on every runtime and platform (the seed of SR-TST-006).
/// </summary>
public sealed class FuzzRandom
{
    private ulong _s0;
    private ulong _s1;
    private ulong _s2;
    private ulong _s3;

    /// <summary>Initializes a generator from a seed.</summary>
    /// <param name="seed">The seed; every value, zero included, gives a usable sequence.</param>
    public FuzzRandom(long seed)
    {
        ulong state = unchecked((ulong)seed);
        _s0 = SplitMix64(ref state);
        _s1 = SplitMix64(ref state);
        _s2 = SplitMix64(ref state);
        _s3 = SplitMix64(ref state);
    }

    /// <summary>Returns the next 64 random bits.</summary>
    /// <returns>The value.</returns>
    public ulong NextUInt64()
    {
        ulong result = unchecked(BitOperations.RotateLeft(unchecked(_s1 * 5), 7) * 9);
        ulong t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = BitOperations.RotateLeft(_s3, 45);
        return result;
    }

    /// <summary>Returns a value from 0 up to, but not including, a bound, without modulo bias.</summary>
    /// <param name="maxExclusive">The bound; at least 1.</param>
    /// <returns>The value.</returns>
    public int Next(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxExclusive, 1);
        return (int)NextUInt64((ulong)maxExclusive);
    }

    /// <summary>Returns a value from 0 up to, but not including, a bound, without modulo bias.</summary>
    /// <param name="maxExclusive">The bound; at least 1.</param>
    /// <returns>The value.</returns>
    public long Next(long maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxExclusive, 1L);
        return (long)NextUInt64((ulong)maxExclusive);
    }

    /// <summary>Returns <see langword="true"/> with a probability of one in <paramref name="oneIn"/>.</summary>
    /// <param name="oneIn">The inverse probability; at least 1.</param>
    /// <returns>The outcome.</returns>
    public bool OneIn(int oneIn)
    {
        return Next(oneIn) == 0;
    }

    /// <summary>Fills a span with random bytes.</summary>
    /// <param name="destination">The span.</param>
    public void NextBytes(Span<byte> destination)
    {
        int i = 0;
        while (i < destination.Length)
        {
            ulong value = NextUInt64();
            for (int b = 0; b < 8 && i < destination.Length; b++, i++)
            {
                destination[i] = (byte)(value >> (8 * b));
            }
        }
    }

    /// <summary>Lemire's nearly divisionless method with rejection: an unbiased value below <paramref name="bound"/>.</summary>
    private ulong NextUInt64(ulong bound)
    {
        ulong low;
        ulong high = Math.BigMul(NextUInt64(), bound, out low);
        if (low < bound)
        {
            ulong threshold = unchecked(0 - bound) % bound;
            while (low < threshold)
            {
                high = Math.BigMul(NextUInt64(), bound, out low);
            }
        }

        return high;
    }

    private static ulong SplitMix64(ref ulong state)
    {
        state = unchecked(state + 0x9E3779B97F4A7C15UL);
        ulong z = state;
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }
}
