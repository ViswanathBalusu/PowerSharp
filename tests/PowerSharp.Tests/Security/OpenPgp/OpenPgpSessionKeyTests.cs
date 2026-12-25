// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Security;
using PowerSharp.Security.OpenPgp;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.OpenPgp;

/// <summary>The session keys of OpenPGP recipients (T23.21.01, FR-ODP-349; RFC 9580).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-349")]
public sealed class OpenPgpSessionKeyTests
{
    private static byte[] MessageOf(string name)
    {
        return Convert.FromBase64String(name switch
        {
            "ecdh" => OpenPgpVectors.Ecdh,
            "rsa" => OpenPgpVectors.Rsa,
            "aes128" => OpenPgpVectors.EcdhAes128,
            "both" => OpenPgpVectors.Both,
            _ => OpenPgpVectors.Ocb,
        });
    }

    private static OpenPgpPrivateKey KeyOf(AsymmetricAlgorithm key)
    {
        return new OpenPgpPrivateKey(Convert.FromBase64String(OpenPgpVectors.PublicKey), key);
    }

    [TestMethod]
    [DataRow("ecdh", false)]
    [DataRow("aes128", false)]
    [DataRow("both", false)]
    [DataRow("rsa", true)]
    [DataRow("both", true)]
    public void MessageOfTheReferenceImplementation_GivesTheSecret(string name, bool withRsa)
    {
        using AsymmetricAlgorithm key = withRsa ? OpenPgpVectors.CreateRsa() : OpenPgpVectors.CreateEcdh();

        OpenPgpStatus status = OpenPgpSessionKey.TryDecrypt(MessageOf(name), [KeyOf(key)], out byte[] secret);

        Assert.AreEqual(OpenPgpStatus.Opened, status);
        CollectionAssert.AreEqual(OpenPgpVectors.Secret, secret);
    }

    [TestMethod]
    public void EncryptionThatTheStandardDoesNotHave_IsUnsupported()
    {
        using ECDiffieHellman key = OpenPgpVectors.CreateEcdh();

        Assert.AreEqual(OpenPgpStatus.Unsupported, OpenPgpSessionKey.TryDecrypt(MessageOf("ocb"), [KeyOf(key)], out _));
    }

    [TestMethod]
    public void MessageForSomeoneElse_NeedsAnotherKey()
    {
        using RSA key = OpenPgpVectors.CreateRsa();

        Assert.AreEqual(OpenPgpStatus.NoKey, OpenPgpSessionKey.TryDecrypt(MessageOf("ecdh"), [KeyOf(key)], out _));
        Assert.AreEqual(OpenPgpStatus.NoKey, OpenPgpSessionKey.TryDecrypt(MessageOf("ecdh"), [], out _));
    }

    [TestMethod]
    [DataRow("rsa")]
    [DataRow("nistP256")]
    [DataRow("nistP384")]
    [DataRow("nistP521")]
    public void Secret_ComesBackWithThePrivateKeyOnly(string kind)
    {
        using var key = OpenPgpTestKey.Create(kind);
        using var other = OpenPgpTestKey.Create(kind);
        byte[] message = OpenPgpSessionKey.Encrypt(OpenPgpVectors.Secret, key.ForSave.Key);

        Assert.AreEqual(OpenPgpStatus.Opened, OpenPgpSessionKey.TryDecrypt(message, [other.ForLoad, key.ForLoad], out byte[] secret));
        CollectionAssert.AreEqual(OpenPgpVectors.Secret, secret);
        Assert.AreEqual(OpenPgpStatus.NoKey, OpenPgpSessionKey.TryDecrypt(message, [other.ForLoad], out _));
    }

    [TestMethod]
    [DataRow("rsa")]
    [DataRow("nistP256")]
    public void AlteredOrCutMessage_IsNeverOpened(string kind)
    {
        using var key = OpenPgpTestKey.Create(kind);
        OpenPgpPrivateKey[] keys = [key.ForLoad];
        byte[] message = OpenPgpSessionKey.Encrypt(OpenPgpVectors.Secret, key.ForSave.Key);

        // The count of the bits of the first integer, after the header of the packet, the version, the key ID and the algorithm. RFC 9580 section 3.2 asks for its check in
        // version 6 packets only; a count that means the same octets changes nothing.
        int count = (message[1] < 192 ? 2 : 3) + 11;

        for (int i = 0; i < message.Length; i++)
        {
            byte[] altered = [.. message];
            altered[i] ^= 0x01;
            OpenPgpStatus status = OpenPgpSessionKey.TryDecrypt(altered, keys, out byte[] secret);
            Assert.IsTrue(status != OpenPgpStatus.Opened || i == count, $"octet {i}");
            CollectionAssert.AreEqual(status == OpenPgpStatus.Opened ? OpenPgpVectors.Secret : [], secret);

            Assert.AreNotEqual(OpenPgpStatus.Opened, OpenPgpSessionKey.TryDecrypt(message.AsSpan(0, i), keys, out _), $"length {i}");
        }
    }

    [TestMethod]
    public void Recipient_IsTheNewestSubkeyForEncryption()
    {
        var recipient = OpenPgpRecipient.FromPublicKey(Convert.FromBase64String(OpenPgpVectors.PublicKey));

        Assert.AreEqual("4932CDF0A7B734C3", recipient.KeyId);
        Assert.IsNull(recipient.ExpiresAt);
        using ECDiffieHellman ecdh = OpenPgpVectors.CreateEcdh();
        Assert.AreEqual("26A329E2BB6FA744", KeyOf(ecdh).KeyId);
    }

    [TestMethod]
    public void KeyThatDoesNotEncrypt_IsNoRecipient()
    {
        using var signing = OpenPgpTestKey.Create("rsa", flags: 0x02);
        using var revoked = OpenPgpTestKey.Create(isRevoked: true);
        using var short_ = OpenPgpTestKey.Create(lifetime: 3600);

        _ = Assert.ThrowsExactly<ArgumentException>(() => OpenPgpRecipient.FromPublicKey(signing.PublicKey));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OpenPgpRecipient.FromPublicKey(revoked.PublicKey));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OpenPgpRecipient.FromPublicKey(OpenPgpVectors.Secret));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OpenPgpRecipient.FromPublicKey([]));
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(1_767_225_600 + 3600), short_.ForSave.ExpiresAt);
    }

    [TestMethod]
    public void PrivateKeyOfAnotherPublicKey_IsRefused()
    {
        using var key = OpenPgpTestKey.Create();
        using var other = OpenPgpTestKey.Create();

        _ = Assert.ThrowsExactly<ArgumentException>(() => new OpenPgpPrivateKey(key.PublicKey, other.PrivateKey));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OpenPgpPrivateKey(key.PublicKey, null!));
    }

    [TestMethod]
    public void PacketInParts_IsJoinedForDataOnly()
    {
        byte[] first = [.. Enumerable.Repeat((byte)1, 512)];
        byte[] parts = [0xC0 | 11, 224 + 9, .. first, 2, 7, 8];

        var reader = new OpenPgpPacketReader(parts);

        Assert.IsTrue(reader.TryRead(out int type, out ReadOnlySpan<byte> body));
        Assert.AreEqual(OpenPgpPacketType.LiteralData, type);
        Assert.IsTrue(body.SequenceEqual((byte[])[.. first, 7, 8]));
        Assert.IsTrue(reader.IsAtEnd);
        parts[0] = 0xC0 | 1;
        var refused = new OpenPgpPacketReader(parts);
        Assert.IsFalse(refused.TryRead(out _, out _));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(191)]
    [DataRow(192)]
    [DataRow(8383)]
    [DataRow(8384)]
    public void WrittenPacket_IsReadAgain(int length)
    {
        byte[] content = [.. Enumerable.Range(0, length).Select(static value => (byte)value)];
        using var stream = new MemoryStream();

        OpenPgpPacketWriter.WritePacket(stream, OpenPgpPacketType.PublicKey, content);

        var reader = new OpenPgpPacketReader(stream.ToArray());
        Assert.IsTrue(reader.TryRead(out _, out ReadOnlySpan<byte> body));
        Assert.IsTrue(body.SequenceEqual(content));
    }
}
