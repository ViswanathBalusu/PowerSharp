// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the generic byte mutators of T36.06.04 (FR-TST-212).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ByteMutatorTests
{
    private static readonly byte[] s_input = [.. Enumerable.Range(0, 64).Select(static i => (byte)(i * 3))];

    private static byte[] Mutate(IMutator mutator, byte[] input, long seed, int maxLength = 4096, IReadOnlyList<byte[]>? dictionary = null)
    {
        return mutator.Mutate(input, new MutationContext(new FuzzRandom(seed), maxLength, dictionary ?? []));
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void All_CoversFlipInsertDeleteSpliceAndInterestingIntegers()
    {
        string[] names = [.. ByteMutators.All.Select(static mutator => mutator.Name)];

        Assert.HasCount(names.Length, names.Distinct(StringComparer.Ordinal).ToArray());
        foreach (string expected in new[] { "byte-flip-bits", "byte-insert-block", "byte-delete-block", "byte-splice", "byte-interesting-integer", "byte-integer-delta", "byte-swap-ranges", "byte-truncate" })
        {
            CollectionAssert.Contains(names, expected);
        }
    }

    [TestMethod]
    public void All_AreByteMutatorsForEveryFormat()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            Assert.AreEqual(MutatorKind.Byte, mutator.Kind, mutator.Name);
            foreach (FuzzInputFormat format in Enum.GetValues<FuzzInputFormat>())
            {
                Assert.IsTrue(mutator.AppliesTo(format), $"{mutator.Name} for {format}");
            }
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Mutate_SameGeneratorState_GivesTheSameBytes()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            for (long seed = 0; seed < 50; seed++)
            {
                CollectionAssert.AreEqual(Mutate(mutator, s_input, seed), Mutate(mutator, s_input, seed), $"{mutator.Name} seed {seed}");
            }
        }
    }

    [TestMethod]
    public void Mutate_NeverChangesTheInputAndRespectsTheLimit()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            foreach (int limit in new[] { 1, 5, 64, 100 })
            {
                for (long seed = 0; seed < 100; seed++)
                {
                    byte[] input = [.. s_input];

                    byte[] output = Mutate(mutator, input, seed, limit);

                    CollectionAssert.AreEqual(s_input, input, mutator.Name);
                    Assert.IsLessThanOrEqualTo(limit, output.Length, $"{mutator.Name} limit {limit} seed {seed}");
                }
            }
        }
    }

    [TestMethod]
    public void Mutate_EmptyInput_GivesSomethingWithoutFailing()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            for (long seed = 0; seed < 20; seed++)
            {
                byte[] output = Mutate(mutator, [], seed);

                Assert.IsLessThanOrEqualTo(4096, output.Length, mutator.Name);
            }
        }
    }

    [TestMethod]
    public void Mutate_TinyInput_DoesNotFail()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            for (long seed = 0; seed < 100; seed++)
            {
                _ = Mutate(mutator, [7], seed);
                _ = Mutate(mutator, [7, 8], seed);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_EveryMutator_ChangesMostInputs()
    {
        foreach (IMutator mutator in ByteMutators.All)
        {
            int changed = Enumerable.Range(0, 200).Count(seed => !Mutate(mutator, s_input, seed).AsSpan().SequenceEqual(s_input));

            Assert.IsGreaterThan(150, changed, mutator.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void InterestingInteger_WritesBoundaryValuesOfAllWidthsInBothByteOrders()
    {
        IMutator mutator = ByteMutators.All.Single(static m => m.Name == "byte-interesting-integer");
        byte[] zeros = new byte[32];
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (long seed = 0; seed < 4_000; seed++)
        {
            byte[] output = Mutate(mutator, zeros, seed);
            for (int i = 0; i < output.Length; i++)
            {
                if (output[i] == 0)
                {
                    continue;
                }

                // The value the mutator wrote starts at the first non-zero byte or before it; test the aligned reads.
                for (int start = Math.Max(0, i - 7); start <= i; start++)
                {
                    foreach (int width in new[] { 2, 4, 8 })
                    {
                        if (start + width <= output.Length)
                        {
                            seen.Add($"{width}:{ByteMutators.ReadInteger(output.AsSpan(start, width), width, bigEndian: false)}");
                            seen.Add($"{width}:{ByteMutators.ReadInteger(output.AsSpan(start, width), width, bigEndian: true)}");
                        }
                    }
                }
            }
        }

        foreach (string expected in new[] { "2:65535", "4:4294967295", "4:2147483647", "4:2147483648", "8:18446744073709551615", "2:32768", "2:256" })
        {
            Assert.IsTrue(seen.Contains(expected), $"Boundary {expected} was never written.");
        }
    }

    [TestMethod]
    public void IntegerDelta_AddsASmallDeltaToOneInteger()
    {
        IMutator mutator = ByteMutators.All.Single(static m => m.Name == "byte-integer-delta");
        byte[] input = new byte[16];
        Array.Fill(input, (byte)100);

        for (long seed = 0; seed < 100; seed++)
        {
            byte[] output = Mutate(mutator, input, seed);

            Assert.HasCount(input.Length, output);
            Assert.IsGreaterThan(0, output.Where((value, index) => value != input[index]).Count());
        }
    }

    [TestMethod]
    public void Splice_CanInsertATokenOfTheDictionary()
    {
        IMutator mutator = ByteMutators.All.Single(static m => m.Name == "byte-splice");
        byte[] token = Encoding.ASCII.GetBytes("MAGICTOKEN");
        bool found = Enumerable.Range(0, 400).Any(seed => Mutate(mutator, s_input, seed, dictionary: [token]).AsSpan().IndexOf(token) >= 0);

        Assert.IsTrue(found);
    }

    [TestMethod]
    public void SwapRanges_KeepsTheMultisetOfBytes()
    {
        IMutator mutator = ByteMutators.All.Single(static m => m.Name == "byte-swap-ranges");

        for (long seed = 0; seed < 100; seed++)
        {
            byte[] output = Mutate(mutator, s_input, seed);

            CollectionAssert.AreEquivalent(s_input, output);
        }
    }

    [TestMethod]
    public void Helpers_ReadAndWriteIntegersInBothByteOrders()
    {
        byte[] buffer = new byte[8];

        ByteMutators.WriteInteger(buffer, 4, 0x01020304, bigEndian: false);
        Assert.AreEqual(0x01020304u, BinaryPrimitives.ReadUInt32LittleEndian(buffer));
        ByteMutators.WriteInteger(buffer, 4, 0x01020304, bigEndian: true);
        Assert.AreEqual(0x01020304u, BinaryPrimitives.ReadUInt32BigEndian(buffer));
        ByteMutators.WriteInteger(buffer, 8, ulong.MaxValue - 1, bigEndian: false);
        Assert.AreEqual(ulong.MaxValue - 1, ByteMutators.ReadInteger(buffer, 8, bigEndian: false));
        ByteMutators.WriteInteger(buffer, 1, 0x1FF, bigEndian: true);
        Assert.AreEqual(0xFFUL, ByteMutators.ReadInteger(buffer, 1, bigEndian: true));
    }
}
