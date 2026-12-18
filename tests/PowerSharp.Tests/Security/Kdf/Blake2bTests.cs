// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Security.Kdf;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Kdf;

/// <summary>
/// Tests of the managed BLAKE2b (T23.20.01, FR-ODP-347), the hash under Argon2: the BLAKE2b-512 digest of "abc" of RFC 7693 Appendix A, and the
/// self-test of RFC 7693 Appendix E, whose "grand hash" (a BLAKE2b-256 over 48 digests: unkeyed and keyed, digest sizes 20, 32, 48 and 64, message
/// sizes 0, 3, 128, 129, 255 and 1,024 of a Fibonacci byte sequence) covers empty messages, block boundaries and keys. The expected bytes are the
/// literals of the RFC.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-347")]
public sealed class Blake2bTests
{
    private static readonly int[] s_digestLengths = [20, 32, 48, 64];
    private static readonly int[] s_messageLengths = [0, 3, 128, 129, 255, 1024];

    [TestMethod]
    public void Hash_Abc_IsTheDigestOfAppendixA()
    {
        byte[] expected = Convert.FromHexString(
            "BA80A53F981C4D0D6A2797B69F12F6E94C212F14685AC4B74B12BB6FDBFFA2D1"
            + "7D87C5392AAB792DC252D5DE4533CC9518D38AA8DBF1925AB92386EDD4009923");
        byte[] digest = new byte[64];

        Blake2b.Hash(Encoding.ASCII.GetBytes("abc"), digest);

        CollectionAssert.AreEqual(expected, digest);
    }

    [TestMethod]
    public void SelfTest_GrandHashOfAppendixE_Matches()
    {
        byte[] expected = Convert.FromHexString("C23A7800D98123BD10F506C61E29DA5603D763B8BBAD2E737F5E765A7BCCD475");
        using var grand = new Blake2b();
        using var single = new Blake2b();
        grand.Initialize(32);
        foreach (int digestLength in s_digestLengths)
        {
            foreach (int messageLength in s_messageLengths)
            {
                byte[] message = Sequence(messageLength, (uint)messageLength);
                byte[] digest = new byte[digestLength];
                single.Initialize(digestLength);
                single.Update(message);
                single.Finish(digest);
                grand.Update(digest);

                byte[] key = Sequence(digestLength, (uint)digestLength);
                single.Initialize(digestLength, key);
                single.Update(message);
                single.Finish(digest);
                grand.Update(digest);
            }
        }

        byte[] result = new byte[32];
        grand.Finish(result);

        CollectionAssert.AreEqual(expected, result);
    }

    [TestMethod]
    public void Update_InPiecesAcrossBlockBoundaries_EqualsOneCall()
    {
        byte[] message = Sequence(1000, 7);
        byte[] whole = new byte[64];
        Blake2b.Hash(message, whole);
        using var hash = new Blake2b();

        foreach (int piece in new[] { 1, 127, 128, 129, 333 })
        {
            hash.Initialize(64);
            for (int offset = 0; offset < message.Length; offset += piece)
            {
                hash.Update(message.AsSpan(offset, Math.Min(piece, message.Length - offset)));
            }

            byte[] pieces = new byte[64];
            hash.Finish(pieces);
            CollectionAssert.AreEqual(whole, pieces, piece.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Arguments_OutOfRange_AreRejected()
    {
        using var hash = new Blake2b();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hash.Initialize(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => hash.Initialize(65));
        Assert.ThrowsExactly<ArgumentException>(() => hash.Initialize(32, new byte[65]));
        hash.Initialize(32);
        Assert.ThrowsExactly<ArgumentException>(() => hash.Finish(new byte[31]));
    }

    // The deterministic sequence of RFC 7693 Appendix E (selftest_seq): a Fibonacci generator seeded with 0xDEAD4BAD * seed, top byte of each term.
    private static byte[] Sequence(int length, uint seed)
    {
        byte[] output = new byte[length];
        uint a = unchecked(0xDEAD4BADu * seed);
        uint b = 1;
        for (int index = 0; index < length; index++)
        {
            uint t = unchecked(a + b);
            a = b;
            b = t;
            output[index] = (byte)(t >> 24);
        }

        return output;
    }
}
