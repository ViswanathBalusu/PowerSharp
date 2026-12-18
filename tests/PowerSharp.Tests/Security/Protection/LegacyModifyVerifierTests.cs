// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Protection;

/// <summary>
/// Tests of <see cref="LegacyModifyVerifier"/> and of the legacy branch of <see cref="ModifyVerifier.Verify"/> (T32.04.02, FR-SEC-092, FR-SEC-230, FR-SEC-232).
/// No PowerPoint 2007 presentation is in the repository, so the PowerPoint 2007 fixtures that FR-SEC-092 asks for are still missing; the vectors here are computed
/// independently of the library, from the algorithm that [MS-OI29500] 2.1.1104 (modifyVerifier) states for PowerPoint: H0 = H(salt || UTF-16LE password), then
/// Hn = H(Hn-1 || iterator as 32-bit little-endian) for the iterator 0 to spinCount - 1, with the hash that <c>cryptAlgorithmSid</c> names. They are the literals
/// of a separate Python program (hashlib) and <see cref="ReferenceHash"/>, a plain loop in this class. They prove the implementation of that algorithm, not that
/// PowerPoint 2007 wrote its files the same way (the order of salt and password in particular).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-092")]
[Requirement("FR-SEC-230")]
[Requirement("FR-SEC-232")]
public sealed class LegacyModifyVerifierTests
{
    private const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private sealed record Vector(string Name, string Sid, string Algorithm, string Password, string Wrong, string Salt, string Hash, uint Spin);

    // Computed by a Python 3.11 program (hashlib); the salts are runs of consecutive bytes.
    private static readonly Vector[] s_vectors =
    [
        new("sha1_50000", "4", "SHA-1", "Password1234_", "Password1234-", "gIGCg4SFhoeIiYqLjI2Ojw==", "h++VcUsp39whUkCvv9TnVtZOXig=", 50000),
        new("sha256_1000", "12", "SHA-256", "Sicher\u00e4heit", "Sicherheit", "MDEyMzQ1Njc4OTo7PD0+Pw==", "MpDWmX4hM8Agv4oVQapZjVkB1MVVVWXb0pYbb3bne8s=", 1000),
        new("sha384_10", "13", "SHA-384", "abc", "abd", "UFFSU1RVVldYWVpbXF1eXw==", "sP8t3CT6Iw2AKO/dKj12eRC/nc2ezIIGfEyWglJsvju0U7+tmbo9zO02tnMwx04Y", 10),
        new("sha512_100000", "14", "SHA-512", "k\U0001d11e-pw", "k-pw", "AAECAwQFBgcICQoLDA0ODw==", "YI2gb+sXW16jpqqfXLpvxmcE5n7hBbfBQ4DooPiiZsscPzR9Qofs9+rr8IaFXYIFiigfKBWhKs7bWp0I38Agqg==", 100000),
        new("md5_2000", "3", "MD5", "old-md5", "old-md4", "oKGio6SlpqeoqaqrrK2urw==", "kVMZUicJgVoFJowvGGJ1Fw==", 2000),
        new("sha1_spin0", "4", "SHA-1", "x", "y", "AQIDBAUGBwgJCgsMDQ4PEA==", "nLdMiJgzt0l7obY2HH1htU3htNQ=", 0),
    ];

    private static readonly string[] s_ps3211 = ["PS3211"];
    private static readonly string[] s_ps2308 = ["PS2308"];

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Element(params (string Name, string Value)[] attributes)
    {
        var builder = new StringBuilder("<p:modifyVerifier xmlns:p=\"" + PresentationNs + "\"");
        foreach ((string name, string value) in attributes)
        {
            builder.Append(' ').Append(name).Append("=\"").Append(value).Append('"');
        }

        return builder.Append("/>").ToString();
    }

    private static string Legacy(string sid, string salt, string hash, string? spin, string cls = "hash", string type = "typeAny")
    {
        var attributes = new List<(string, string)>
        {
            ("cryptProviderType", "rsaFull"),
            ("cryptAlgorithmClass", cls),
            ("cryptAlgorithmType", type),
            ("cryptAlgorithmSid", sid),
        };
        if (spin is not null)
        {
            attributes.Add(("spinCount", spin));
        }

        attributes.Add(("saltData", salt));
        attributes.Add(("hashData", hash));
        return Element([.. attributes]);
    }

    private static string Legacy(Vector vector)
    {
        return Legacy(vector.Sid, vector.Salt, vector.Hash, vector.Spin.ToString(CultureInfo.InvariantCulture));
    }

    private static ModifyVerifier Read(string xml, Run run)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent());
        return ModifyVerifier.Read(reader, run.Scope, "/ppt/presentation.xml");
    }

    private static WriteProtectionCheck Verify(string xml, string password, Run run)
    {
        ModifyVerifier verifier = Read(xml, run);
        using var secret = SecretValue.FromChars(password);
        return verifier.Verify(secret, run.Scope);
    }

#pragma warning disable CA5350, CA5351 // The reference loop covers the legacy hashes MD5 and SHA-1 that the algorithm names.
    private static byte[] HashData(string algorithm, byte[] data)
    {
        return algorithm switch
        {
            "MD5" => MD5.HashData(data),
            "SHA-1" => SHA1.HashData(data),
            "SHA-256" => SHA256.HashData(data),
            "SHA-384" => SHA384.HashData(data),
            "SHA-512" => SHA512.HashData(data),
            _ => throw new ArgumentException("The test supports five hashes.", nameof(algorithm)),
        };
    }
#pragma warning restore CA5350, CA5351

    /// <summary>The password hash as the note of [MS-OI29500] words it, as plainly as possible and independent of the library.</summary>
    private static byte[] ReferenceHash(string algorithm, byte[] salt, string password, uint spin)
    {
        byte[] current = HashData(algorithm, [.. salt, .. Encoding.Unicode.GetBytes(password)]);
        for (uint i = 0; i < spin; i++)
        {
            byte[] iterator = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(iterator, i);
            current = HashData(algorithm, [.. current, .. iterator]);
        }

        return current;
    }

    private static string B64(byte[] bytes)
    {
        return Convert.ToBase64String(bytes);
    }

    private static byte[] Salt(int length, byte first = 0x10)
    {
        byte[] salt = new byte[length];
        for (int i = 0; i < salt.Length; i++)
        {
            salt[i] = (byte)(first + i);
        }

        return salt;
    }

    // ---- verification -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Verify_VectorsFromAnIndependentImplementation_AcceptTheRightPasswordAndRejectTheWrongOne()
    {
        foreach (Vector vector in s_vectors)
        {
            using var run = new Run();
            ModifyVerifier verifier = Read(Legacy(vector), run);
            using var right = SecretValue.FromChars(vector.Password);
            using var wrong = SecretValue.FromChars(vector.Wrong);

            Assert.IsTrue(verifier.IsLegacyForm, vector.Name);
            Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(right, run.Scope), vector.Name);
            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(wrong, run.Scope), vector.Name + " wrong");
            Assert.IsEmpty(run.Codes, vector.Name);
        }
    }

    [TestMethod]
    public void ReferenceHash_ReproducesTheLiteralsOfTheIndependentProgram()
    {
        // Ties the two sources of expectation together: the loop of this class gives the Python literals.
        foreach (Vector vector in s_vectors)
        {
            byte[] expected = Convert.FromBase64String(vector.Hash);
            byte[] actual = ReferenceHash(vector.Algorithm, Convert.FromBase64String(vector.Salt), vector.Password, vector.Spin);

            CollectionAssert.AreEqual(expected, actual, vector.Name);
        }
    }

    [TestMethod]
    public void Verify_SweepOfHashesSpinCountsAndSaltSizes_AgreesWithTheReferenceLoop()
    {
        (string Sid, string Algorithm)[] hashes = [("3", "MD5"), ("4", "SHA-1"), ("12", "SHA-256"), ("13", "SHA-384"), ("14", "SHA-512")];
        foreach ((string sid, string algorithm) in hashes)
        {
            foreach (uint spin in new uint[] { 0, 1, 2, 3, 17, 300 })
            {
                foreach (int saltSize in new[] { 1, 16, 65 })
                {
                    using var run = new Run();
                    byte[] salt = Salt(saltSize, 0xA0);
                    string xml = Legacy(sid, B64(salt), B64(ReferenceHash(algorithm, salt, "p\u00e4ss", spin)), spin.ToString(CultureInfo.InvariantCulture));
                    string label = algorithm + "/" + spin + "/" + saltSize;

                    Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(xml, "p\u00e4ss", run), label);
                    Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(xml, "pass", run), label + " wrong");
                }
            }
        }
    }

    [TestMethod]
    public void Verify_PasswordsAroundTheChunkSize_AgreeWithTheReferenceLoop()
    {
        byte[] salt = Salt(16);
        foreach (int length in new[] { 0, 1, 255, 256, 257, 512, 513 })
        {
            using var run = new Run();
            string password = new string('x', Math.Max(length - 1, 0)) + (length > 0 ? "\u00e9" : string.Empty);
            string xml = Legacy("4", B64(salt), B64(ReferenceHash("SHA-1", salt, password, 3)), "3");

            Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(xml, password, run), "length " + length);
            Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(xml, password + "!", run), "length " + length + " plus one");
        }
    }

#pragma warning disable CA5350 // The deviating hashes are SHA-1, the hash that PowerPoint 2007 uses by default.
    [TestMethod]
    public void Verify_HashWithTheDeviationsOfOtherSchemes_IsNotAccepted()
    {
        // Each wrong hash is built the way another scheme does it: the salt after the password, the iterator in front (agile encryption), a big-endian iterator,
        // an iterator that starts at 1, the password as UTF-8, spinCount + 1 iterations (the initial hash counted as an iteration) and no salt at all.
        byte[] salt = Salt(16);
        byte[] password = Encoding.Unicode.GetBytes("secret");
        byte[] saltAfter = SHA1.HashData([.. password, .. salt]);
        byte[] prepended = SHA1.HashData([.. salt, .. password]);
        byte[] bigEndian = prepended;
        byte[] startsAtOne = prepended;
        byte[] utf8 = SHA1.HashData([.. salt, .. Encoding.UTF8.GetBytes("secret")]);
        byte[] unsalted = SHA1.HashData(password);
        for (uint i = 0; i < 4; i++)
        {
            byte[] iterator = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(iterator, i);
            byte[] swapped = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(swapped, i);
            byte[] shifted = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(shifted, i + 1);
            saltAfter = SHA1.HashData([.. saltAfter, .. iterator]);
            prepended = SHA1.HashData([.. iterator, .. prepended]);
            bigEndian = SHA1.HashData([.. bigEndian, .. swapped]);
            startsAtOne = SHA1.HashData([.. startsAtOne, .. shifted]);
            utf8 = SHA1.HashData([.. utf8, .. iterator]);
            unsalted = SHA1.HashData([.. unsalted, .. iterator]);
        }

        byte[] correctPlusOne = ReferenceHash("SHA-1", salt, "secret", 5);
        foreach ((string name, byte[] hash) in new[]
        {
            ("salt after password", saltAfter), ("iterator in front", prepended), ("big endian", bigEndian), ("starts at one", startsAtOne),
            ("utf-8", utf8), ("no salt", unsalted), ("one iteration more", correctPlusOne),
        })
        {
            using var run = new Run();

            Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(Legacy("4", B64(salt), B64(hash), "4"), "secret", run), name);
        }

        using var control = new Run();
        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(Legacy("4", B64(salt), B64(ReferenceHash("SHA-1", salt, "secret", 4)), "4"), "secret", control));
    }

#pragma warning restore CA5350

    [TestMethod]
    public void Verify_TheNameOfTheHashComesFromTheIdentifier_NotFromTheLengthOfTheStoredHash()
    {
        byte[] salt = Salt(16);
        byte[] sha1 = ReferenceHash("SHA-1", salt, "pw", 2);
        using var run = new Run();

        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(Legacy("4", B64(salt), B64(sha1), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(Legacy("12", B64(salt), B64(sha1), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(Legacy("4", B64(salt), B64(sha1[..19]), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(Legacy("4", B64(salt), B64([.. sha1, 0]), "2"), "pw", run));
    }

    [TestMethod]
    public void Verify_ProviderAttributesAndExtraAttributes_DoNotChangeTheResult()
    {
        // cryptProviderType and cryptProvider name the provider that hashed; the hash is the same. An attribute the model does not know is kept, not read.
        Vector vector = s_vectors[0];
        using var run = new Run();
        string xml = Element(
            ("cryptProviderType", "rsaAES"),
            ("cryptProvider", "Microsoft Enhanced RSA and AES Cryptographic Provider"),
            ("cryptAlgorithmClass", "hash"),
            ("cryptAlgorithmType", "typeAny"),
            ("cryptAlgorithmSid", vector.Sid),
            ("spinCount", "50000"),
            ("saltData", vector.Salt),
            ("hashData", vector.Hash),
            ("vendorNote", "kept"));

        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(xml, vector.Password, run));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Verify_SameDocumentManyTimes_GivesTheSameAnswer()
    {
        Vector vector = s_vectors[1];
        using var run = new Run();
        ModifyVerifier verifier = Read(Legacy(vector), run);
        using var right = SecretValue.FromChars(vector.Password);
        using var wrong = SecretValue.FromChars(vector.Wrong);

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(right, run.Scope));
            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(wrong, run.Scope));
        }
    }

    // ---- algorithms that cannot be verified (PS3211) ------------------------------------------------------------------------------------

    [TestMethod]
    public void Verify_AlgorithmThatCannotBeComputed_ReportsPs3211AndIsNotVerifiable()
    {
        string salt = "AAECAwQFBgcICQoLDA0ODw==";
        string hash = "AAAAAAAAAAAAAAAAAAAAAAAAAAA=";
        (string Name, string Xml)[] cases =
        [
            ("MD2", Legacy("1", salt, hash, "10")),
            ("MD4", Legacy("2", salt, hash, "10")),
            ("sid 5", Legacy("5", salt, hash, "10")),
            ("sid 99", Legacy("99", salt, hash, "10")),
            ("sid not a number", Legacy("four", salt, hash, "10")),
            ("sid negative", Legacy("-4", salt, hash, "10")),
            ("no sid", Element(("spinCount", "10"), ("saltData", salt), ("hashData", hash))),
            ("class custom", Legacy("4", salt, hash, "10", cls: "custom")),
            ("type custom", Legacy("4", salt, hash, "10", type: "custom")),
            ("extension algorithm", Element(("cryptAlgorithmClass", "hash"), ("cryptAlgorithmType", "custom"), ("cryptAlgorithmSid", "4"), ("algIdExt", "32780"), ("spinCount", "10"), ("saltData", salt), ("hashData", hash))),
            ("extension algorithm of type any", Element(("cryptAlgorithmSid", "4"), ("algIdExt", "32780"), ("spinCount", "10"), ("saltData", salt), ("hashData", hash))),
            ("empty element", Element()),
        ];

        foreach ((string name, string xml) in cases)
        {
            using var run = new Run();

            WriteProtectionCheck check = Verify(xml, "secret", run);

            Assert.AreEqual(WriteProtectionCheck.NotVerifiable, check, name);
            CollectionAssert.AreEqual(s_ps3211, run.Codes, name);
            Assert.AreEqual("/ppt/presentation.xml", run.Sink.Diagnostics[0].Location?.PartName, name);
            Assert.IsFalse(run.Sink.Diagnostics[0].Message.Contains("secret", StringComparison.Ordinal), "A diagnostic never carries the password.");
        }
    }

    [TestMethod]
    public void Verify_UnsupportedAlgorithmAskedTwice_IsReportedOnce()
    {
        using var run = new Run();
        ModifyVerifier verifier = Read(Legacy("2", "AAAA", "AAAA", "1"), run);
        using var secret = SecretValue.FromChars("x");

        _ = verifier.Verify(secret, run.Scope);
        _ = verifier.Verify(secret, run.Scope);

        CollectionAssert.AreEqual(s_ps3211, run.Codes);
    }

    [TestMethod]
    public void ResolveHash_NamesTheHashOfEveryIdentifierPowerPointUses()
    {
        using var run = new Run();
        (string Sid, EncryptionHashAlgorithm Hash)[] cases =
        [
            ("1", EncryptionHashAlgorithm.Unknown),
            ("2", EncryptionHashAlgorithm.Unknown),
            ("3", EncryptionHashAlgorithm.Md5),
            ("4", EncryptionHashAlgorithm.Sha1),
            ("12", EncryptionHashAlgorithm.Sha256),
            ("13", EncryptionHashAlgorithm.Sha384),
            ("14", EncryptionHashAlgorithm.Sha512),
            ("15", EncryptionHashAlgorithm.Unknown),
            ("0", EncryptionHashAlgorithm.Unknown),
        ];

        foreach ((string sid, EncryptionHashAlgorithm hash) in cases)
        {
            Assert.AreEqual(hash, LegacyModifyVerifier.ResolveHash(Read(Legacy(sid, "AAAA", "AAAA", "1"), run)), sid);
        }

        // Without cryptAlgorithmClass and cryptAlgorithmType the identifier alone decides.
        Assert.AreEqual(
            EncryptionHashAlgorithm.Sha1,
            LegacyModifyVerifier.ResolveHash(Read(Element(("cryptAlgorithmSid", "4"), ("spinCount", "1")), run)));
    }

    // ---- damaged values (PS2308) ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Verify_UnusableValue_IsReportedOnceAndNoPasswordMatches()
    {
        string good = "AAECAwQFBgcICQoLDA0ODw==";
        string[] elements =
        [
            Legacy("4", good, "not base64!", "10"),
            Legacy("4", "not base64!", good, "10"),
            Legacy("4", good, string.Empty, "10"),
            Legacy("4", string.Empty, good, "10"),
            Legacy("4", good, good, "ten"),
            Legacy("4", good, good, "-1"),
            Legacy("4", good, good, "4294967296"),
            Legacy("4", good, good, spin: null),
            Element(("cryptAlgorithmSid", "4"), ("spinCount", "10"), ("saltData", good)),
            Element(("cryptAlgorithmSid", "4"), ("spinCount", "10"), ("hashData", good)),
        ];

        foreach (string xml in elements)
        {
            using var run = new Run();
            ModifyVerifier verifier = Read(xml, run);
            using var secret = SecretValue.FromChars("anything");

            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(secret, run.Scope), xml);
            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(secret, run.Scope), xml);
            CollectionAssert.AreEqual(s_ps2308, run.Codes, xml);
        }
    }

    // ---- limits, cancellation, secrets (FR-SEC-230, FR-SEC-232) ---------------------------------------------------------------------------

    [TestMethod]
    public void Verify_SpinCountBeyondTheLimit_FailsBeforeHashing()
    {
        using var run = new Run();
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Verify(Legacy("4", "AAECAwQFBgcICQoLDA0ODw==", "AAAAAAAAAAAAAAAAAAAAAAAAAAA=", "4294967295"), "pw", run));

        Assert.AreEqual(LimitIds.MaxEncryptionSpinCount, exception.LimitId);
        Assert.IsLessThan(2000, stopwatch.ElapsedMilliseconds, "A spin-count bomb must not be iterated.");
        Assert.Contains("PS0511", run.Codes);
    }

    [TestMethod]
    public void Verify_SpinCountAtTheLimit_IsVerified()
    {
        byte[] salt = Salt(16);
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 40 });

        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(Legacy("4", B64(salt), B64(ReferenceHash("SHA-1", salt, "pw", 40)), "40"), "pw", run));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Verify(Legacy("4", B64(salt), B64(ReferenceHash("SHA-1", salt, "pw", 41)), "41"), "pw", run));
    }

    [TestMethod]
    public void Verify_Cancelled_StopsWithOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation: cancellation.Token);
        ModifyVerifier verifier = Read(Legacy(s_vectors[0]), run);
        using var secret = SecretValue.FromChars(s_vectors[0].Password);
        cancellation.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => verifier.Verify(secret, run.Scope));
    }

    [TestMethod]
    public void Verify_DisposedOrMissingPassword_IsRefused()
    {
        using var run = new Run();
        ModifyVerifier verifier = Read(Legacy(s_vectors[0]), run);
        var secret = SecretValue.FromChars("pw");
        secret.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(secret, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => verifier.Verify(null!, run.Scope));
    }

    [TestMethod]
    public void Verify_OfTheIsoFormToTheLegacyVerifier_IsAnArgumentError()
    {
        using var run = new Run();
        ModifyVerifier iso = Read(Element(("algorithmName", "SHA-512"), ("hashValue", "AAAA"), ("saltValue", "AAAA"), ("spinValue", "1")), run);

        _ = Assert.ThrowsExactly<ArgumentException>(() => LegacyModifyVerifier.Verify(iso, "pw", run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => LegacyModifyVerifier.Verify(null!, "pw", run.Scope));
    }

    [TestMethod]
    public void ComputeSaltedHash_GivesTheSizeOfEveryHashAndTheIsoWrapperRefusesMd5()
    {
        using var run = new Run();
        byte[] salt = Salt(16);
        (EncryptionHashAlgorithm Hash, string Name, int Size)[] cases =
        [
            (EncryptionHashAlgorithm.Md5, "MD5", 16),
            (EncryptionHashAlgorithm.Sha1, "SHA-1", 20),
            (EncryptionHashAlgorithm.Sha256, "SHA-256", 32),
            (EncryptionHashAlgorithm.Sha384, "SHA-384", 48),
            (EncryptionHashAlgorithm.Sha512, "SHA-512", 64),
        ];

        foreach ((EncryptionHashAlgorithm hash, string name, int size) in cases)
        {
            byte[] destination = new byte[64];

            int written = ModifyVerifier.ComputeSaltedHash(hash, salt, "pw", 7, run.Scope, destination);

            Assert.AreEqual(size, written, name);
            CollectionAssert.AreEqual(ReferenceHash(name, salt, "pw", 7), destination[..written], name);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.ComputeIsoHash(EncryptionHashAlgorithm.Md5, salt, "pw", 1, run.Scope, new byte[64]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.ComputeSaltedHash(EncryptionHashAlgorithm.Md4, salt, "pw", 1, run.Scope, new byte[64]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.ComputeSaltedHash(EncryptionHashAlgorithm.Md5, salt, "pw", 1, run.Scope, new byte[15]));
    }
}
