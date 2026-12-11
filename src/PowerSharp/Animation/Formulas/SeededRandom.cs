// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation.Formulas;

/// <summary>
/// The deterministic random number source of animation formulas and random presets (spec 20, FR-ANI-421, FR-ANI-431): a pure function
/// from a seed and an index to a 64-bit value, so that repeated evaluation, every platform and every runtime version give the same
/// numbers. It is not <see cref="Random"/>, whose algorithm is unspecified.
/// </summary>
/// <remarks>
/// <para>
/// The generator is the counter form of SplitMix64 (Steele, Lea and Flood, 2014; the output function is the 64-bit finalizer
/// <c>z = (z ^ (z &gt;&gt; 30)) * 0xBF58476D1CE4E5B9; z = (z ^ (z &gt;&gt; 27)) * 0x94D049BB133111EB; z ^ (z &gt;&gt; 31)</c>): the value at
/// <c>index</c> is the finalizer applied to <c>seed + (index + 1) * 0x9E3779B97F4A7C15</c> with wrapping 64-bit arithmetic. With seed 0
/// the values at index 0, 1 and 2 are <c>0xE220A8397B1DCDAF</c>, <c>0x6E789E6AA1B965F4</c> and <c>0x06C45D188009454F</c>, the published
/// output of SplitMix64 for that seed. Only integer arithmetic is used, and a value in [0, 1) is the top 53 bits of the 64-bit value
/// times 2^-53, which is exact, so no floating-point rounding can differ between platforms.
/// </para>
/// <para>
/// The source has no state: a caller asks for the value at an index and gets the same answer every time. The formula evaluator uses the
/// position of the <c>rand</c> call in the formula as the index, so one evaluation of a formula, and every later one with the same
/// seed, sees the same numbers, and two calls of <c>rand</c> in one formula see different ones. A consumer that needs a sequence takes
/// increasing indices. The generator is not suitable for cryptography.
/// </para>
/// </remarks>
/// <param name="Seed">The 64-bit seed. Seeds that differ in any bit give unrelated sequences.</param>
public readonly record struct SeededRandom(ulong Seed)
{
    private const ulong Gamma = 0x9E3779B97F4A7C15UL;
    private const double TwoToMinus53 = 1.0 / 9007199254740992.0;

    /// <summary>
    /// Creates the seed that the engine derives for one time node of one slide and one iteration (FR-ANI-421): the three numbers are
    /// folded into 64 bits with the SplitMix64 finalizer, so that neighbouring numbers give unrelated seeds.
    /// </summary>
    /// <param name="slideId">The ID of the slide.</param>
    /// <param name="timeNodeId">The ID of the time node (<c>p:cTn/@id</c>).</param>
    /// <param name="iteration">The zero-based index of the iteration; a negative index is taken as its 32-bit two's complement.</param>
    /// <returns>The random source for those three numbers.</returns>
    public static SeededRandom FromIds(uint slideId, uint timeNodeId, int iteration)
    {
        ulong state = Mix(Gamma ^ slideId);
        state = Mix(state ^ timeNodeId);
        state = Mix(state ^ unchecked((uint)iteration));
        return new SeededRandom(state);
    }

    /// <summary>Gets the 64-bit value at an index.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <returns>The value; it depends only on <see cref="Seed"/> and <paramref name="index"/>.</returns>
    public ulong UInt64At(ulong index)
    {
        unchecked
        {
            return Mix(Seed + ((index + 1UL) * Gamma));
        }
    }

    /// <summary>Gets the number in [0, 1) at an index.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <returns>The top 53 bits of <see cref="UInt64At(ulong)"/> as a fraction; never 1.</returns>
    public double DoubleAt(ulong index)
    {
        return (UInt64At(index) >> 11) * TwoToMinus53;
    }

    private static ulong Mix(ulong value)
    {
        unchecked
        {
            ulong z = value;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
