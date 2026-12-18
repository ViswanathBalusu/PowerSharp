// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Tests.Security.Ciphers;

/// <summary>
/// Tests of the managed RC4 cipher (T32.02.02, FR-SEC-073): the keystream of RFC 6229 for 40-, 64-, 128- and 256-bit keys at 13 offsets (the vectors of the
/// RFC, which an independent Python implementation reproduced), the three classic known-answer pairs of RC4, continuation of the stream across calls,
/// in-place use, re-keying, and the argument checks.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-073")]
public sealed class Rc4Tests
{
    // Key, offset, the 16 keystream bytes at that offset: RFC 6229 section 2 (keys 0102030405, 0102030405060708, 01..10 and 01..20).
    private static readonly string[] s_rfc6229 =
    [
        "0102030405 0 b2396305f03dc027ccc3524a0a1118a8",
        "0102030405 16 6982944f18fc82d589c403a47a0d0919",
        "0102030405 240 28cb1132c96ce286421dcaadb8b69eae",
        "0102030405 256 1cfcf62b03eddb641d77dfcf7f8d8c93",
        "0102030405 496 42b7d0cdd918a8a33dd51781c81f4041",
        "0102030405 512 6459844432a7da923cfb3eb4980661f6",
        "0102030405 752 ec10327bde2beefd18f9277680457e22",
        "0102030405 768 eb62638d4f0ba1fe9fca20e05bf8ff2b",
        "0102030405 1008 45129048e6a0ed0b56b490338f078da5",
        "0102030405 1520 3294f744d8f9790507e70f62e5bbceea",
        "0102030405 2032 1eb14a0c13b3bf47fa2a0ba93ad45b8b",
        "0102030405 3056 f2e30f9bd102ecbf75aaade9bc35c43c",
        "0102030405 4080 068326a2118416d21f9d04b2cd1ca050",
        "0102030405060708 0 97ab8a1bf0afb96132f2f67258da15a8",
        "0102030405060708 16 8263efdb45c4a18684ef87e6b19e5b09",
        "0102030405060708 240 9636ebc9841926f4f7d1f362bddf6e18",
        "0102030405060708 256 d0a990ff2c05fef5b90373c9ff4b870a",
        "0102030405060708 496 73239f1db7f41d80b643c0c52518ec63",
        "0102030405060708 512 163b319923a6bdb4527c626126703c0f",
        "0102030405060708 752 49d6c8af0f97144a87df21d91472f966",
        "0102030405060708 768 44173a103b6616c5d5ad1cee40c863d0",
        "0102030405060708 1008 273c9c4b27f322e4e716ef53a47de7a4",
        "0102030405060708 1520 1fe8986713f07c3d9ae1c163ff8cf9d3",
        "0102030405060708 2032 0a0127abb44484b9fbef5abcae1b579f",
        "0102030405060708 3056 26b51ea37df8e1d6f76fc3b66a7429b3",
        "0102030405060708 4080 d5fa5a3469d29aaaf83d23589db8c85b",
        "0102030405060708090a0b0c0d0e0f10 0 9ac7cc9a609d1ef7b2932899cde41b97",
        "0102030405060708090a0b0c0d0e0f10 16 5248c4959014126a6e8a84f11d1a9e1c",
        "0102030405060708090a0b0c0d0e0f10 240 065902e4b620f6cc36c8589f66432f2b",
        "0102030405060708090a0b0c0d0e0f10 256 d39d566bc6bce3010768151549f3873f",
        "0102030405060708090a0b0c0d0e0f10 496 b6d1e6c4a5e4771cad79538df295fb11",
        "0102030405060708090a0b0c0d0e0f10 512 c68c1d5c559a974123df1dbc52a43b89",
        "0102030405060708090a0b0c0d0e0f10 752 c5ecf88de897fd57fed301701b82a259",
        "0102030405060708090a0b0c0d0e0f10 768 eccbe13de1fcc91c11a0b26c0bc8fa4d",
        "0102030405060708090a0b0c0d0e0f10 1008 e7a72574f8782ae26aabcf9ebcd66065",
        "0102030405060708090a0b0c0d0e0f10 1520 b40110c4190b5622a96116b0017ed297",
        "0102030405060708090a0b0c0d0e0f10 2032 d03d1bc03cd33d70dff9fa5d71963ebd",
        "0102030405060708090a0b0c0d0e0f10 3056 fabeb76028ade2d0e48722e46c4615a3",
        "0102030405060708090a0b0c0d0e0f10 4080 ff38265c1642c1abe8d3c2fe5e572bf8",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 0 eaa6bd25880bf93d3f5d1e4ca2611d91",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 16 cfa45c9f7e714b54bdfa80027cb14380",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 240 114ae344ded71b35f2e60febad727fd8",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 256 02e1e7056b0f623900496422943e97b6",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 496 91cb93c787964e10d9527d999c6f936b",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 512 49b18b42f8e8367cbeb5ef104ba1c7cd",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 752 87084b3ba700bade955610672745b374",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 768 e7a7b9e9ec540d5ff43bdb12792d1b35",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 1008 c799b596738f6b018c76c74b1759bd90",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 1520 40f250b26d1f096a4afd4c340a588815",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 2032 f656abccf88dd827027b2ce917d464ec",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 3056 8aed95ee5b0dcbfbef4eb21d3a3f52f9",
        "0102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f20 4080 a13a7c79c7e119b5ab0296ab28c300b9",
    ];

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    // The 16 keystream bytes at an offset, from encrypting zeros: the stream is the output for a zero input.
    private static byte[] KeystreamAt(byte[] key, int offset)
    {
        using var cipher = new Rc4Cipher(key);
        byte[] zeros = new byte[offset + 16];
        cipher.Process(zeros, zeros);
        return zeros[offset..];
    }

    [TestMethod]
    public void Keystream_MatchesRfc6229ForEveryKeyAndOffset()
    {
        foreach (string row in s_rfc6229)
        {
            string[] parts = row.Split(' ');

            byte[] stream = KeystreamAt(Hex(parts[0]), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));

            CollectionAssert.AreEqual(Hex(parts[2]), stream, row);
        }
    }

    [TestMethod]
    public void Transform_MatchesTheKnownAnswerPairs()
    {
        (string Key, string Plain, string Cipher)[] pairs =
        [
            ("Key", "Plaintext", "bbf316e8d940af0ad3"),
            ("Wiki", "pedia", "1021bf0420"),
            ("Secret", "Attack at dawn", "45a01f645fc35b383552544b9bf5"),
        ];
        foreach ((string key, string plain, string cipher) in pairs)
        {
            byte[] input = Encoding.ASCII.GetBytes(plain);
            byte[] output = new byte[input.Length];

            Rc4Cipher.Transform(Encoding.ASCII.GetBytes(key), input, output);

            CollectionAssert.AreEqual(Hex(cipher), output, key);
        }
    }

    [TestMethod]
    public void Process_ContinuesTheStreamAcrossCalls()
    {
        byte[] key = Hex("0102030405060708090a0b0c0d0e0f10");
        byte[] whole = KeystreamAt(key, 0).Concat(KeystreamAt(key, 16)).ToArray();
        using var cipher = new Rc4Cipher(key);
        byte[] first = new byte[7];
        byte[] second = new byte[25];

        cipher.Process(first, first);
        cipher.Process(second, second);

        CollectionAssert.AreEqual(whole[..7], first);
        CollectionAssert.AreEqual(whole[7..32], second);
    }

    [TestMethod]
    public void Process_InPlaceEqualsSeparateBuffers()
    {
        byte[] key = [1, 2, 3, 4, 5];
        byte[] plain = Enumerable.Range(0, 300).Select(static i => (byte)(i * 31)).ToArray();
        byte[] separate = new byte[plain.Length];
        byte[] inPlace = [.. plain];
        Rc4Cipher.Transform(key, plain, separate);

        using (var cipher = new Rc4Cipher(key))
        {
            cipher.Process(inPlace);
        }

        CollectionAssert.AreEqual(separate, inPlace);
        Rc4Cipher.Transform(key, separate, separate);
        CollectionAssert.AreEqual(plain, separate);
    }

    [TestMethod]
    public void Initialize_StartsANewStream()
    {
        byte[] first = Hex("0102030405");
        byte[] second = Hex("0102030405060708");
        using var cipher = new Rc4Cipher(first);
        cipher.Process(new byte[100]);

        cipher.Initialize(second);
        byte[] stream = new byte[16];
        cipher.Process(stream);

        CollectionAssert.AreEqual(Hex("97ab8a1bf0afb96132f2f67258da15a8"), stream);
    }

    [TestMethod]
    public void Key_OfOneAnd256BytesIsAccepted_AndOtherLengthsAreNot()
    {
        using var shortest = new Rc4Cipher(new byte[1]);
        using var longest = new Rc4Cipher(new byte[256]);

        Assert.ThrowsExactly<ArgumentException>(() => new Rc4Cipher(ReadOnlySpan<byte>.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => new Rc4Cipher(new byte[257]));
    }

    [TestMethod]
    public void Process_RejectsAShortOrPartlyOverlappingDestination()
    {
        using var cipher = new Rc4Cipher([1, 2, 3, 4, 5]);
        byte[] buffer = new byte[32];

        Assert.ThrowsExactly<ArgumentException>(() => cipher.Process(buffer.AsSpan(0, 16), buffer.AsSpan(0, 8)));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.Process(buffer.AsSpan(0, 16), buffer.AsSpan(4, 16)));
        cipher.Process(buffer.AsSpan(8, 8), buffer.AsSpan(8, 8));
        cipher.Process(buffer.AsSpan(0, 8), buffer.AsSpan(16, 8));
    }

    [TestMethod]
    public void Dispose_ClearsTheStateAndRefusesFurtherUse_UntilTheCipherIsKeyedAgain()
    {
        var cipher = new Rc4Cipher(Hex("0102030405"));
        cipher.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => cipher.Process(new byte[4]));

        cipher.Initialize(Hex("0102030405"));
        byte[] stream = new byte[16];
        cipher.Process(stream);
        CollectionAssert.AreEqual(Hex("b2396305f03dc027ccc3524a0a1118a8"), stream);
    }
}
