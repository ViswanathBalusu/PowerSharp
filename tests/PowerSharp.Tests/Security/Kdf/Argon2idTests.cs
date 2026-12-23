// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Security.Kdf;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Kdf;

/// <summary>
/// Tests of the managed Argon2 (T23.20.01, FR-ODP-347) against the test vectors of RFC 9106 section 5: the Argon2id vector of section 5.3, which
/// the ODF reader and writer use, and the Argon2d and Argon2i vectors of sections 5.1 and 5.2, which check the data-dependent and the
/// data-independent indexing on their own (Argon2id is the two joined). Each vector is checked for its tag, its pre-hashing digest and the first and
/// last four words of the memory after every pass, which the RFC lists. All expected values are the literals of the RFC.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-347")]
public sealed class Argon2idTests
{
    // The inputs that all three vectors share: 32 KiB, 3 passes, 4 lanes, a 32-byte tag.
    private static readonly byte[] s_password = Filled(32, 0x01);
    private static readonly byte[] s_salt = Filled(16, 0x02);
    private static readonly byte[] s_secret = Filled(8, 0x03);
    private static readonly byte[] s_associatedData = Filled(12, 0x04);
    private static readonly Argon2Parameters s_parameters = new(Iterations: 3, MemoryKiB: 32, Lanes: 4);

    private static readonly Vector s_argon2id = new(
        Argon2Type.Argon2id,
        "2889de487eb42ae500c0007ed9252f1069eadec40d5765b485de6dc2437a67b8546a2f0acc1a0882db8fcf74714b472e94df421a5da1112ffa11434370a1e997",
        [
            ["6b2e09f10671bd43", "f69f5c27918a21be", "dea7810ea41290e1", "6787f7171870f893", "377fa81666dc7f2b", "50e586398a9c39c8", "6f732732a550924a", "81f88b28683ea8e5"],
            ["3653ec9d01583df9", "69ef53a72d1e1fd3", "35635631744ab54f", "599512e96a37ab6e", "4d4b435cea35caa6", "c582210d99ad1359", "d087971b36fd6d77", "a55222a93754c692"],
            ["942363968ce597a4", "a22448c0bdad5760", "a5f80662b6fa8748", "a0f9b9ce392f719f", "d723359b485f509b", "cb78824f42375111", "35bc8cc6e83b1875", "0b012846a40f346a"],
        ],
        "0d640df58d78766c08c037a34a8b53c9d01ef0452d75b65eb52520e96b01e659");

    private static readonly Vector s_argon2d = new(
        Argon2Type.Argon2d,
        "b8819791a0359660bb7709c85fa48f04d5d82c05c5f215ccdb885491717cf757082c28b951be381410b5fc2eb7274033b9fdc7ae672bcaac5d179097a4af3109",
        [
            ["db2fea6b2c6f5c8a", "719413be00f82634", "a1e3f6dd42aa25cc", "3ea8efd4d55ac0d1", "28d17914aea9734c", "6a4622176522e398", "951aa08aeecb2c05", "6a6c49d2cb75d5b6"],
            ["d3801200410f8c0d", "0bf9e8a6e442ba6d", "e2ca92fe9c541fcc", "6269fe6db177a388", "9eacfcfbdb3ce0fc", "07dedaeb0aee71ac", "074435fad91548f4", "2dbfff23f31b5883"],
            ["5f047b575c5ff4d2", "f06985dbf11c91a8", "89efb2759f9a8964", "7486a73f62f9b142", "57cfb9d20479da49", "4099654bc6607f69", "f142a1126075a5c8", "c341b3ca45c10da5"],
        ],
        "512b391b6f1162975371d30919734294f868e3be3984f3c1a13a4db9fabe4acb");

    private static readonly Vector s_argon2i = new(
        Argon2Type.Argon2i,
        "c46065815276a0b3e731731c902f1fd80cf776907fbb7b6a5ca72e7b56011feeca446c86dd75b9469a5e6879dec4b72d0863fb939b982e5f397cc7d164fddaa9",
        [
            ["f8f9e84545db08f6", "9b073a5c87aa2d97", "d1e868d75ca8d8e4", "349634174e1aebcc", "975f596583745e30", "e349bdd7edeb3092", "b751a689b7a83659", "c570f2ab2a86cf00"],
            ["b2e4ddfcf76dc85a", "4ffd0626c89a2327", "4af1440fff212980", "1e77299c7408505b", "e4274fd675d1e1d6", "903fffb7c4a14c98", "7e5db55def471966", "421b3c6e9555b79d"],
            ["af2a8bd8482c2f11", "785442294fa55e6d", "9256a768529a7f96", "25a1c1f5bb953766", "68cf72fccc7112b9", "91e8c6f8bb0ad70d", "4f59c8bd65cbb765", "71e436f035f30ed0"],
        ],
        "c814d9d1dc7f37aa13f0d77f2494bda1c8de6b016dd388d29952a4c4672b6ce8");

    [TestMethod]
    public void Compute_Argon2idVectorOfSection5_3_GivesItsTagAndBlocks()
    {
        AssertVector(s_argon2id);
    }

    [TestMethod]
    public void Compute_Argon2dVectorOfSection5_1_GivesItsTagAndBlocks()
    {
        AssertVector(s_argon2d);
    }

    [TestMethod]
    public void Compute_Argon2iVectorOfSection5_2_GivesItsTagAndBlocks()
    {
        AssertVector(s_argon2i);
    }

    // The three tests above run the vector instructions of the processor where it has them.
    [TestMethod]
    public void Compute_TheThreeVectorsWithoutVectorInstructions_GiveTheirTagsAndBlocks()
    {
        Argon2id.ScalarOnly = true;
        try
        {
            AssertVector(s_argon2id);
            AssertVector(s_argon2d);
            AssertVector(s_argon2i);
        }
        finally
        {
            Argon2id.ScalarOnly = false;
        }
    }

    [TestMethod]
    public void ComputePreHash_TheThreeVectors_GiveTheirPreHashingDigests()
    {
        using var hash = new Blake2b();
        foreach (Vector vector in new[] { s_argon2id, s_argon2d, s_argon2i })
        {
            byte[] digest = new byte[64];

            Argon2id.ComputePreHash(hash, vector.Type, s_password, s_salt, s_secret, s_associatedData, s_parameters, 32, digest);

            Assert.AreEqual(vector.PreHash, Convert.ToHexStringLower(digest), vector.Type.ToString());
        }
    }

    [TestMethod]
    public void DeriveKey_WithoutSecretAndAssociatedData_EqualsComputeWithEmptyOnes()
    {
        var parameters = new Argon2Parameters(Iterations: 2, MemoryKiB: 64, Lanes: 2);
        byte[] derived = new byte[32];
        byte[] computed = new byte[32];
        ulong[] memory = new ulong[parameters.MemoryWords];

        Argon2id.DeriveKey(s_password, s_salt, parameters, derived);
        Argon2id.Compute(Argon2Type.Argon2id, s_password, s_salt, default, default, parameters, computed, memory);

        CollectionAssert.AreEqual(computed, derived);
        Assert.IsTrue(memory.All(static word => word == 0), "The memory is cleared after the derivation.");
    }

    [TestMethod]
    public void DeriveKey_ChangingAnyInput_ChangesTheKey()
    {
        var parameters = new Argon2Parameters(Iterations: 1, MemoryKiB: 16, Lanes: 1);
        byte[] baseline = Derive(s_password, s_salt, parameters, 32);

        CollectionAssert.AreNotEqual(baseline, Derive(Filled(32, 0x05), s_salt, parameters, 32));
        CollectionAssert.AreNotEqual(baseline, Derive(s_password, Filled(16, 0x06), parameters, 32));
        CollectionAssert.AreNotEqual(baseline, Derive(s_password, s_salt, parameters with { Iterations = 2 }, 32));
        CollectionAssert.AreNotEqual(baseline, Derive(s_password, s_salt, parameters with { MemoryKiB = 24 }, 32));
        CollectionAssert.AreNotEqual(baseline, Derive(s_password, s_salt, parameters with { MemoryKiB = 16, Lanes = 2 }, 32));
        CollectionAssert.AreNotEqual(baseline, Derive(s_password, s_salt, parameters, 33).AsSpan(0, 32).ToArray(), "The tag length is hashed into H_0.");
    }

    [TestMethod]
    public void DeriveKey_MemoryThatIsNotAMultipleOfFourLanes_IsRoundedDown()
    {
        // m' = 4p * floor(m / 4p): 39 KiB in 4 lanes fills 32 blocks, but m itself enters H_0, so the tag differs from that of m = 32.
        var odd = new Argon2Parameters(Iterations: 1, MemoryKiB: 39, Lanes: 4);

        Assert.AreEqual(32L, odd.BlockCount);
        Assert.AreEqual(32L * 128, odd.MemoryWords);
        CollectionAssert.AreNotEqual(Derive(s_password, s_salt, odd with { MemoryKiB = 32 }, 32), Derive(s_password, s_salt, odd, 32));
    }

    [TestMethod]
    public void DeriveKey_LongTag_UsesTheChainOfTheVariableLengthHash()
    {
        // A tag longer than 64 bytes is W_1 || ... || W_r || V_(r+1) (RFC 9106 section 3.3): its first 32 bytes are those of V_1, which is
        // BLAKE2b-512(LE32(T) || A) and differs with T, so only the length and the determinism are checked here, plus the distinctness of the halves.
        var parameters = new Argon2Parameters(Iterations: 1, MemoryKiB: 8, Lanes: 1);
        byte[] first = Derive(s_password, s_salt, parameters, 100);
        byte[] second = Derive(s_password, s_salt, parameters, 100);

        Assert.HasCount(100, first);
        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreNotEqual(first.AsSpan(0, 32).ToArray(), first.AsSpan(32, 32).ToArray());
    }

    [TestMethod]
    public void Parameters_OutsideTheRangesOfRfc9106_AreRejected()
    {
        byte[] key = new byte[32];

        Assert.IsFalse(new Argon2Parameters(0, 64, 1).IsValid());
        Assert.IsFalse(new Argon2Parameters(1, 64, 0).IsValid());
        Assert.IsFalse(new Argon2Parameters(1, 15, 2).IsValid(), "At least 8 KiB per lane.");
        Assert.IsFalse(new Argon2Parameters(1, int.MaxValue, Argon2Parameters.MaxLanes + 1).IsValid());
        Assert.IsTrue(new Argon2Parameters(1, 16, 2).IsValid());
        Assert.ThrowsExactly<ArgumentException>(() => Argon2id.DeriveKey(s_password, s_salt, new Argon2Parameters(1, 7, 1), key));
        Assert.ThrowsExactly<ArgumentException>(() => Argon2id.DeriveKey(s_password, s_salt, new Argon2Parameters(1, 8, 1), new byte[3]));
        Assert.ThrowsExactly<ArgumentException>(() => Argon2id.DeriveKey(s_password, s_salt, new Argon2Parameters(1, 16, 1), key, new ulong[(16 * 128) - 1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => Argon2id.Compute((Argon2Type)3, s_password, s_salt, default, default, new Argon2Parameters(1, 8, 1), key, new ulong[8 * 128]));
    }

    [TestMethod]
    public void DeriveKey_Checkpoint_IsCalledOncePerSliceAndCanStopTheDerivation()
    {
        var parameters = new Argon2Parameters(Iterations: 2, MemoryKiB: 16, Lanes: 1);
        int calls = 0;
        ulong[] memory = new ulong[parameters.MemoryWords];

        Argon2id.DeriveKey(s_password, s_salt, parameters, new byte[32], memory, () => calls++);
        Assert.AreEqual(8, calls, "Four slices in each of two passes.");

        Assert.ThrowsExactly<OperationCanceledException>(
            () => Argon2id.DeriveKey(s_password, s_salt, parameters, new byte[32], memory, static () => throw new OperationCanceledException()));
        Assert.IsTrue(memory.All(static word => word == 0), "The memory is cleared also when the derivation stops.");
    }

    private static void AssertVector(Vector vector)
    {
        byte[] tag = new byte[32];
        ulong[] memory = new ulong[s_parameters.MemoryWords];
        var seen = new List<string[]>();

        Argon2id.Compute(
            vector.Type,
            s_password,
            s_salt,
            s_secret,
            s_associatedData,
            s_parameters,
            tag,
            memory,
            passCompleted: (pass, matrix) =>
            {
                // Block 0 words 0 to 3 and block 31 words 124 to 127, as the RFC prints them.
                int last = 31 * 128;
                seen.Add([
                    Hex(matrix[0]), Hex(matrix[1]), Hex(matrix[2]), Hex(matrix[3]),
                    Hex(matrix[last + 124]), Hex(matrix[last + 125]), Hex(matrix[last + 126]), Hex(matrix[last + 127]),
                ]);
            });

        Assert.AreEqual(vector.Tag, Convert.ToHexStringLower(tag), "tag");
        Assert.HasCount(3, seen);
        for (int pass = 0; pass < 3; pass++)
        {
            CollectionAssert.AreEqual(vector.Blocks[pass], seen[pass], "pass " + pass.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static byte[] Derive(byte[] password, byte[] salt, Argon2Parameters parameters, int length)
    {
        byte[] key = new byte[length];
        Argon2id.DeriveKey(password, salt, parameters, key);
        return key;
    }

    private static string Hex(ulong word)
    {
        return word.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static byte[] Filled(int length, byte value)
    {
        byte[] bytes = new byte[length];
        Array.Fill(bytes, value);
        return bytes;
    }

    private sealed record Vector(Argon2Type Type, string PreHash, string[][] Blocks, string Tag);
}
