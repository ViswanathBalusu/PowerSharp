// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Testing.Security;

/// <summary>How a deck of <see cref="ProtectedDecks"/> is protected.</summary>
public enum DeckProtection
{
    /// <summary>It has a password.</summary>
    Password,

    /// <summary>It was opened with an OpenPGP key.</summary>
    OpenPgp,
}

/// <summary>Decks that were loaded from encrypted files, for the tests of code that copies a deck in memory (FR-SEC-058, FR-ODP-349). Other test projects link this file.</summary>
internal static class ProtectedDecks
{
    /// <summary>The public key of the OpenPGP decks, as the reference implementation of OpenPGP exported it: a P-256 key for signatures, and a P-256 and an RSA subkey for encryption.</summary>
    public const string PublicKey =
        "mFIEaVW5ABMIKoZIzj0DAQcCAwTsg32BQEGPvIdE3eD06xBgHobLWhXQkeGTT/7swxH5B8qxeUDwRENzMyz99NNJfLzP+7j6+L+YTblzYERPT2tDtARlY2RoiKMEExMIAEsWIQSYaGZEq0tqZMx+og1lvGlZ" +
        "YmUn1AUCaVW5ABsUgAAAAAAEAA5tYW51MiwyLjUrMS4xMiwwLDMCGyMCCwkCFQgCFgICHgUCF4AACgkQZbxpWWJlJ9TYGgD9FljzeO9+KJTbbP4f2oPPbpoWHkeIcHCmPNUGCq77kKcA/j2EQ9iq3ffCtPkE" +
        "hPMpV1bvv1keFF1gEFZFeXs6kYFruFYEaVW5ABIIKoZIzj0DAQcCAwSIbWO4qCvpap86d5C52blBtkF5/yP+drSgEpZd45bmpn9NDfTCIwfLQSzTFQTjhWaYc2BajurpWlS8WbSTnS8oAwEIB4iUBBgTCAA8" +
        "FiEEmGhmRKtLamTMfqINZbxpWWJlJ9QFAmlVuQAbFIAAAAAABAAObWFudTIsMi41KzEuMTIsMCwzAhsMAAoJEGW8aVliZSfUTFMBAIm/iHjSlkXtjWS5i+EMV0C9I1ZKpWY1j9ejc68G2wn1AQDjaCEPX7Fr" +
        "733GEoZS7+AExWU9kodbxrk/p7wAwsj/LbkBDQRpVbkAAQgA7dc8M/zlusD6Cvq6hdWQ+ci0MzH5cXzjAVeEv5bLkyrSFlrIv7V+rgF7I6qdzHbgDGDnEUPAU6eZlwzY62ipOfcTo7IMICYNQTeOPpIbflRx" +
        "5LQ4vGZyfNOcU1RF2PRj04YlFLLS8PIfx5ipqUexuMQCv79j3Yd5/kVtnv36Hiaur6pu3+shHkA8VrNlwVa4RdcsXzpqqQpCesyvC6jo/II4Y6o2nFO+LvHlteomfHzfIMbnjO4O71wQEiVP5maMCSDfFkUG" +
        "yCKe2IBw8vkv1WYHT3relj0lI0chy/spMigfbSdb3Bdf73NDkvKajtR2lhWlUSrat2TfYi1oPjF/cQARAQABiJQEGBMIADwWIQSYaGZEq0tqZMx+og1lvGlZYmUn1AUCaVW5ABsUgAAAAAAEAA5tYW51Miwy" +
        "LjUrMS4xMiwwLDMCGwwACgkQZbxpWWJlJ9TxdwD/ZG34GeNlpaggUtoTtNTVM3JSJ1QGaZlaFeUSw2Qh/wcA/ioQeZTJGcE+I6EaC6TcZjUEc3omI+6Lzi+IJFWdnUpu";

    private const string Password = "a password of a test";

    /// <summary>Encrypts a deck and opens it again.</summary>
    /// <param name="deck">The deck, which stays as it is.</param>
    /// <param name="protection">How it is encrypted. A deck for an OpenPGP key goes through an ODP file.</param>
    /// <returns>The deck, which the caller disposes.</returns>
    public static Presentation Open(Presentation deck, DeckProtection protection)
    {
        ArgumentNullException.ThrowIfNull(deck);
        using var file = new MemoryStream();
        if (protection == DeckProtection.Password)
        {
            using var password = SecretValue.FromChars(Password);
            using var copy = new MemoryStream();
            deck.Save(copy, DocumentFormat.Pptx);
            using var plain = Presentation.Load(copy.ToArray());
            plain.Security.SetPassword(password, new EncryptionSettings { SpinCount = 10_000 });
            plain.Save(file, DocumentFormat.Pptx);
            return Presentation.Load(file.ToArray(), new LoadOptions { Password = password });
        }

        // Without the RSA subkey, which is the last one: a recipient is the newest key for encryption, and this class can compute the P-256 key only.
        byte[] publicKey = Convert.FromBase64String(PublicKey);
        publicKey = publicKey[..publicKey.AsSpan().IndexOf<byte>([0xB9, 0x01, 0x0D, 0x04])];
        deck.Save(file, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Encryption = new OdfEncryptionOptions { OpenPgpRecipients = [OpenPgpRecipient.FromPublicKey(publicKey)] } } });
        using ECDiffieHellman key = CreatePrivateKey(publicKey);
        return Presentation.Load(file.ToArray(), new LoadOptions { Odp = new OdpLoadOptions { OpenPgpKeys = [new OpenPgpPrivateKey(publicKey, key)] } });
    }

    /// <summary>Gets whether a save of a deck keeps the protection: with the password, or by refusing to write a plain file.</summary>
    /// <param name="deck">The deck.</param>
    /// <param name="protection">The protection.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsProtected(Presentation deck, DeckProtection protection)
    {
        ArgumentNullException.ThrowIfNull(deck);
        using var file = new MemoryStream();
        try
        {
            deck.Save(file, DocumentFormat.Pptx);
        }
        catch (FeatureNotSupportedException)
        {
            return protection == DeckProtection.OpenPgp && file.Length == 0;
        }

        if (protection == DeckProtection.OpenPgp)
        {
            return false;
        }

        try
        {
            using var plain = Presentation.Load(file.ToArray());
            return false;
        }
        catch (EncryptedDocumentException)
        {
            using var password = SecretValue.FromChars(Password);
            using var again = Presentation.Load(file.ToArray(), new LoadOptions { Password = password });
            return again.Security.HasPassword;
        }
    }

    // The key is computed from the hash of a text, and the same computation gave the reference implementation its key. The public point is in the subkey, after the name of the curve.
    private static ECDiffieHellman CreatePrivateKey(byte[] publicKey)
    {
        ReadOnlySpan<byte> curve = [0x12, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07, 0x02, 0x03, 0x04];
        int point = publicKey.AsSpan().IndexOf(curve) + curve.Length;
        return ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publicKey[point..(point + 32)], Y = publicKey[(point + 32)..(point + 64)] },
            D = SHA256.HashData([.. Encoding.UTF8.GetBytes("PowerSharp P-256"), 0]),
        });
    }
}
