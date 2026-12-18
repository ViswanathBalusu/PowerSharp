// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Testing;
using BlowfishCipher = PowerSharp.Security.Ciphers.Blowfish;

namespace PowerSharp.Tests.Security.Ciphers;

/// <summary>
/// Tests of the managed Blowfish block cipher (T23.14.02, FR-ODP-341, FR-ODP-345): the test vectors that Eric Young published with Bruce Schneier's
/// description of the cipher (https://www.schneier.com/wp-content/uploads/2015/12/vectors-2.txt: 34 ECB vectors with 8-byte keys and 24 variable-key-length
/// vectors with keys of 1 to 24 bytes), in both directions; the initial P-array and S-boxes against the digits of pi that the test computes with
/// big-integer arithmetic (the tables of the cipher were generated from pi by a script, not typed); in-place use; and the argument checks. The CFB-64
/// vector of the same file is run with the ODF decryptor in <c>BlowfishCfbDecryptorTests</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-341")]
[Requirement("FR-ODP-345")]
public sealed class BlowfishTests
{
    // Key, clear text, cipher text: "ecb test data (taken from the DES validation tests)" of vectors-2.txt, in its order.
    private static readonly string[] s_ecb =
    [
        "0000000000000000 0000000000000000 4EF997456198DD78",
        "FFFFFFFFFFFFFFFF FFFFFFFFFFFFFFFF 51866FD5B85ECB8A",
        "3000000000000000 1000000000000001 7D856F9A613063F2",
        "1111111111111111 1111111111111111 2466DD878B963C9D",
        "0123456789ABCDEF 1111111111111111 61F9C3802281B096",
        "1111111111111111 0123456789ABCDEF 7D0CC630AFDA1EC7",
        "0000000000000000 0000000000000000 4EF997456198DD78",
        "FEDCBA9876543210 0123456789ABCDEF 0ACEAB0FC6A0A28D",
        "7CA110454A1A6E57 01A1D6D039776742 59C68245EB05282B",
        "0131D9619DC1376E 5CD54CA83DEF57DA B1B8CC0B250F09A0",
        "07A1133E4A0B2686 0248D43806F67172 1730E5778BEA1DA4",
        "3849674C2602319E 51454B582DDF440A A25E7856CF2651EB",
        "04B915BA43FEB5B6 42FD443059577FA2 353882B109CE8F1A",
        "0113B970FD34F2CE 059B5E0851CF143A 48F4D0884C379918",
        "0170F175468FB5E6 0756D8E0774761D2 432193B78951FC98",
        "43297FAD38E373FE 762514B829BF486A 13F04154D69D1AE5",
        "07A7137045DA2A16 3BDD119049372802 2EEDDA93FFD39C79",
        "04689104C2FD3B2F 26955F6835AF609A D887E0393C2DA6E3",
        "37D06BB516CB7546 164D5E404F275232 5F99D04F5B163969",
        "1F08260D1AC2465E 6B056E18759F5CCA 4A057A3B24D3977B",
        "584023641ABA6176 004BD6EF09176062 452031C1E4FADA8E",
        "025816164629B007 480D39006EE762F2 7555AE39F59B87BD",
        "49793EBC79B3258F 437540C8698F3CFA 53C55F9CB49FC019",
        "4FB05E1515AB73A7 072D43A077075292 7A8E7BFA937E89A3",
        "49E95D6D4CA229BF 02FE55778117F12A CF9C5D7A4986ADB5",
        "018310DC409B26D6 1D9D5C5018F728C2 D1ABB290658BC778",
        "1C587F1C13924FEF 305532286D6F295A 55CB3774D13EF201",
        "0101010101010101 0123456789ABCDEF FA34EC4847B268B2",
        "1F1F1F1F0E0E0E0E 0123456789ABCDEF A790795108EA3CAE",
        "E0FEE0FEF1FEF1FE 0123456789ABCDEF C39E072D9FAC631D",
        "0000000000000000 FFFFFFFFFFFFFFFF 014933E0CDAFF6E4",
        "FFFFFFFFFFFFFFFF 0000000000000000 F21E9A77B71C49BC",
        "0123456789ABCDEF 0000000000000000 245946885754369A",
        "FEDCBA9876543210 FFFFFFFFFFFFFFFF 6B5C5A9C5D9E0A5A",
    ];

    // "set_key test data" of vectors-2.txt: the key is the first n bytes of F0E1D2C3B4A5968778695A4B3C2D1E0F0011223344556677 (n = 1 to 24), the clear text
    // FEDCBA9876543210 and the cipher text the listed one, in the order of n.
    private const string SetKeyClear = "FEDCBA9876543210";
    private const string SetKeyBytes = "F0E1D2C3B4A5968778695A4B3C2D1E0F0011223344556677";

    private static readonly string[] s_setKeyCipher =
    [
        "F9AD597C49DB005E",
        "E91D21C1D961A6D6",
        "E9C2B70A1BC65CF3",
        "BE1E639408640F05",
        "B39E44481BDB1E6E",
        "9457AA83B1928C0D",
        "8BB77032F960629D",
        "E87A244E2CC85E82",
        "15750E7A4F4EC577",
        "122BA70B3AB64AE0",
        "3A833C9AFFC537F6",
        "9409DA87A90F6BF2",
        "884F80625060B8B4",
        "1F85031C19E11968",
        "79D9373A714CA34F",
        "93142887EE3BE15C",
        "03429E838CE2D14B",
        "A4299E27469FF67B",
        "AFD5AED1C1BC96A8",
        "10851C0E3858DA9F",
        "E6F51ED79B9DB21F",
        "64A6E14AFD36B46F",
        "80C7D7D45A5479AD",
        "05044B62FA52D080",
    ];

    // ---- the published vectors ----

    [TestMethod]
    public void EncryptBlock_EcbVectors_ProduceThePublishedCipherText()
    {
        Assert.HasCount(34, s_ecb);
        foreach (string line in s_ecb)
        {
            string[] parts = line.Split(' ');
            using var cipher = new BlowfishCipher(Convert.FromHexString(parts[0]));
            byte[] output = new byte[8];
            cipher.EncryptBlock(Convert.FromHexString(parts[1]), output);
            Assert.AreEqual(parts[2], Convert.ToHexString(output), "key " + parts[0] + " clear " + parts[1]);
        }
    }

    [TestMethod]
    public void DecryptBlock_EcbVectors_ProduceThePublishedClearText()
    {
        foreach (string line in s_ecb)
        {
            string[] parts = line.Split(' ');
            using var cipher = new BlowfishCipher(Convert.FromHexString(parts[0]));
            byte[] output = new byte[8];
            cipher.DecryptBlock(Convert.FromHexString(parts[2]), output);
            Assert.AreEqual(parts[1], Convert.ToHexString(output), "key " + parts[0] + " cipher " + parts[2]);
        }
    }

    [TestMethod]
    public void Blocks_VariableKeyLengthVectors_MatchForEveryKeyLengthFromOneToTwentyFourBytes()
    {
        Assert.HasCount(24, s_setKeyCipher);
        for (int length = 1; length <= 24; length++)
        {
            byte[] key = Convert.FromHexString(SetKeyBytes[..(length * 2)]);
            using var cipher = new BlowfishCipher(key);
            byte[] encrypted = new byte[8];
            cipher.EncryptBlock(Convert.FromHexString(SetKeyClear), encrypted);
            Assert.AreEqual(s_setKeyCipher[length - 1], Convert.ToHexString(encrypted), "encrypt, key length " + length);

            byte[] decrypted = new byte[8];
            cipher.DecryptBlock(Convert.FromHexString(s_setKeyCipher[length - 1]), decrypted);
            Assert.AreEqual(SetKeyClear, Convert.ToHexString(decrypted), "decrypt, key length " + length);
        }
    }

    [TestMethod]
    public void Blocks_LongestKey_RoundTripsAndDiffersFromAShorterKey()
    {
        byte[] key = [.. Enumerable.Range(1, 56).Select(static i => (byte)i)];
        byte[] block = [0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x11, 0x22, 0x33];
        using var longKey = new BlowfishCipher(key);
        using var shortKey = new BlowfishCipher(key.AsSpan(0, 55));
        byte[] sealedLong = new byte[8];
        byte[] sealedShort = new byte[8];
        longKey.EncryptBlock(block, sealedLong);
        shortKey.EncryptBlock(block, sealedShort);
        CollectionAssert.AreNotEqual(sealedLong, sealedShort, "Every key byte takes part in the schedule.");
        byte[] opened = new byte[8];
        longKey.DecryptBlock(sealedLong, opened);
        CollectionAssert.AreEqual(block, opened);
    }

    // ---- the tables ----

    [TestMethod]
    public void InitialState_IsTheFirst1042WordsOfThePiFraction()
    {
        uint[] expected = PiWords(BlowfishCipher.PArrayLength + (BlowfishCipher.SBoxCount * BlowfishCipher.SBoxLength));

        Assert.AreEqual(1042, expected.Length);
        CollectionAssert.AreEqual(expected, BlowfishCipher.InitialState.ToArray());
        Assert.AreEqual(0x243F6A88u, BlowfishCipher.InitialState[0], "pi = 3.243F6A88 85A308D3 13198A2E 03707344 ...");
        Assert.AreEqual(0x85A308D3u, BlowfishCipher.InitialState[1]);
    }

    // ---- the arguments ----

    [TestMethod]
    public void Constructor_KeyOutsideOneToFiftySixBytes_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new BlowfishCipher([]));
        Assert.ThrowsExactly<ArgumentException>(() => new BlowfishCipher(new byte[57]));
        using var smallest = new BlowfishCipher(new byte[1]);
        using var largest = new BlowfishCipher(new byte[56]);
    }

    [TestMethod]
    public void Blocks_WrongLengths_Throw()
    {
        using var cipher = new BlowfishCipher(new byte[16]);
        Assert.ThrowsExactly<ArgumentException>(() => cipher.EncryptBlock(new byte[7], new byte[8]));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.EncryptBlock(new byte[9], new byte[8]));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.EncryptBlock(new byte[8], new byte[7]));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.DecryptBlock(new byte[8], new byte[7]));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.DecryptBlock(new byte[16], new byte[8]));
    }

    [TestMethod]
    public void Blocks_InPlace_GiveTheSameResultAsSeparateBuffers()
    {
        byte[] key = Convert.FromHexString("0123456789ABCDEFF0E1D2C3B4A59687");
        using var cipher = new BlowfishCipher(key);
        byte[] block = Convert.FromHexString("FEDCBA9876543210");
        byte[] separate = new byte[8];
        cipher.EncryptBlock(block, separate);

        byte[] inPlace = [.. block];
        cipher.EncryptBlock(inPlace, inPlace);
        CollectionAssert.AreEqual(separate, inPlace);

        cipher.DecryptBlock(inPlace, inPlace);
        CollectionAssert.AreEqual(block, inPlace);
    }

    [TestMethod]
    public void Blocks_AfterDispose_Throw()
    {
        var cipher = new BlowfishCipher(new byte[16]);
        cipher.Dispose();
        cipher.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => cipher.EncryptBlock(new byte[8], new byte[8]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => cipher.DecryptBlock(new byte[8], new byte[8]));
    }

    // The first words of the fraction of pi, as 32-bit words, by Machin's formula pi = 16 arctan(1/5) - 4 arctan(1/239) in fixed-point big-integer
    // arithmetic with 128 guard bits: independent of the script that generated the tables of the cipher.
    private static uint[] PiWords(int count)
    {
        int bits = (count * 32) + 128;
        BigInteger scale = BigInteger.One << bits;
        BigInteger pi = (16 * ArctanOfInverse(5, scale)) - (4 * ArctanOfInverse(239, scale));
        BigInteger fraction = pi - (3 * scale);
        uint[] words = new uint[count];
        for (int i = 0; i < count; i++)
        {
            words[i] = (uint)((fraction >> (bits - (32 * (i + 1)))) & uint.MaxValue);
        }

        return words;
    }

    private static BigInteger ArctanOfInverse(int x, BigInteger scale)
    {
        BigInteger term = scale / x;
        BigInteger total = term;
        BigInteger square = (BigInteger)x * x;
        int n = 1;
        int sign = -1;
        while (!term.IsZero)
        {
            term /= square;
            n += 2;
            total += sign * (term / n);
            sign = -sign;
        }

        return total;
    }
}
