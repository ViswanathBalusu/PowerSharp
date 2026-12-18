// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics;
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
/// Tests of <see cref="ModifyVerifier"/> (T32.04.01, FR-SEC-090, FR-SEC-091, SR-SEC-007, FR-SEC-230, FR-SEC-232). The expected hashes come from two sources that share
/// no code with the library: literals computed by a separate Python program (hashlib; H0 = H(salt || UTF-16LE password), Hn = H(Hn-1 || iterator as 32-bit
/// little-endian) for the iterator 0 to spin - 1), and <see cref="ReferenceHash"/>, a straightforward loop over <c>HashData</c> in this class. The vectors cover
/// SHA-1, SHA-256, SHA-384 and SHA-512, spin counts 0, 1, 10, 1,000, 5,000 and 100,000, a 32-byte salt, non-ASCII and non-BMP passwords. No presentation that
/// PowerPoint 365 wrote is in the repository, so the PowerPoint 365 SHA-512 fixtures that the backlog asks for are still missing; see the report of the task.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-090")]
[Requirement("FR-SEC-091")]
[Requirement("FR-SEC-230")]
[Requirement("FR-SEC-232")]
[Requirement("SR-SEC-007")]
public sealed class ModifyVerifierTests
{
    private const string PresentationNs = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private sealed record Vector(string Name, string Algorithm, string Password, string Wrong, string Salt, string Hash, uint Spin);

    // Computed by gen.py (Python 3.11, hashlib); the salts are runs of consecutive bytes.
    private static readonly Vector[] s_vectors =
    [
        new("sha512_default", "SHA-512", "Pa55w0rd-\u00dcn\u00efcode", "pa55w0rd-\u00dcn\u00efcode", "AAECAwQFBgcICQoLDA0ODw==", "wNAuRbIdSDNLhCbW7uE/PLaypktRKvUY/27s0XomTbKfBMIX2UVwONFNV5N8uC3QbhGLxnVLXk8OCU7pmihJkg==", 100000),
        new("sha256_salt32", "SHA-256", "Secret 123", "Secret 124", "QEFCQ0RFRkdISUpLTE1OT1BRUlNUVVZXWFlaW1xdXl8=", "teT+uDTZ2dMN7BMVO1Er1Sj6Jz47pIROEUKT4dkrqls=", 1000),
        new("sha1_5000", "SHA-1", "Password1234_", "Password1234-", "gIGCg4SFhoeIiYqLjI2Ojw==", "dsGNTMdoqNJbxh4tYL9boeGUoZE=", 5000),
        new("sha384_10", "SHA-384", "abc", "abd", "ICEiIyQlJicoKSorLC0uLw==", "8stY35wG8tAQ5C+sEllTrjmCWSCy66UOPrZVdPp0dAh+TEfeDlwDH0azW2kvP+mO", 10),
        new("sha512_astral", "SHA-512", "k\U0001d11e", "k", "wMHCw8TFxsfIycrLzM3Ozw==", "6VA4T3iHoHcEUo6MicY4UeuNNQq+Xs76WcUDt6Vww8+/YG7dwhToxLGWPchOZwo2v6r6udO1EMUDzzChSzGO8w==", 1),
        new("sha512_spin0", "SHA-512", "tiny", "Tiny", "REVGR0hJSktMTU5PUFFSUw==", "W2B98y9iGolJW6MH2L94/lzm+8Uz3IZXMl7gmI5SF06UVCKY/kcMb1jo4JalxBzS8nS2Ywlz2KmhectHmxd3KA==", 0),
    ];

    private static readonly string[] s_attributeOrder = ["hashValue", "algorithmName", "vendorNote", "saltValue", "spinValue"];
    private static readonly string[] s_ps3211 = ["PS3211"];
    private static readonly string[] s_ps2308 = ["PS2308"];
    private static readonly string[] s_unsupportedNames = ["MD5", "MD2", "RIPEMD-160", "WHIRLPOOL", "SHA512", "sha-512", "SHA-512 ", "SHA1", string.Empty];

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

    private static string IsoElement(string algorithm, string hash, string salt, string? spin)
    {
        return spin is null
            ? Element(("algorithmName", algorithm), ("hashValue", hash), ("saltValue", salt))
            : Element(("algorithmName", algorithm), ("hashValue", hash), ("saltValue", salt), ("spinValue", spin));
    }

    private static string IsoElement(Vector vector)
    {
        return IsoElement(vector.Algorithm, vector.Hash, vector.Salt, vector.Spin.ToString(System.Globalization.CultureInfo.InvariantCulture));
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

    private static string Write(ModifyVerifier verifier)
    {
        var text = new StringWriter();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            verifier.Write(writer);
        }

        return text.ToString();
    }

#pragma warning disable CA5350 // SHA-1 is one of the four hashes that FR-SEC-091 requires.
    private static byte[] HashData(string algorithm, byte[] data)
    {
        return algorithm switch
        {
            "SHA-1" => SHA1.HashData(data),
            "SHA-256" => SHA256.HashData(data),
            "SHA-384" => SHA384.HashData(data),
            "SHA-512" => SHA512.HashData(data),
            _ => throw new ArgumentException("The test supports four hashes.", nameof(algorithm)),
        };
    }
#pragma warning restore CA5350

    /// <summary>The ISO password hash as the specification words it, written as plainly as possible and independent of the library.</summary>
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

    // ---- reading and preserving (FR-SEC-090, SR-SEC-007) ----------------------------------------------------------------------------

    [TestMethod]
    public void Read_IsoForm_ReadsTheValuesAndKeepsEveryAttributeInOrder()
    {
        using var run = new Run();
        string xml = Element(
            ("hashValue", "wNAuRbIdSDNLhCbW7uE/PLaypktRKvUY/27s0XomTbKfBMIX2UVwONFNV5N8uC3QbhGLxnVLXk8OCU7pmihJkg=="),
            ("algorithmName", "SHA-512"),
            ("vendorNote", "kept"),
            ("saltValue", "AAECAwQFBgcICQoLDA0ODw=="),
            ("spinValue", "100000"));

        ModifyVerifier verifier = Read(xml, run);

        Assert.IsFalse(verifier.IsLegacyForm);
        Assert.IsTrue(verifier.IsWellFormed);
        Assert.AreEqual("SHA-512", verifier.AlgorithmName);
        Assert.AreEqual(100000u, verifier.SpinCount);
        CollectionAssert.AreEqual(Enumerable.Range(0, 16).Select(static i => (byte)i).ToArray(), verifier.Salt.ToArray());
        Assert.HasCount(64, verifier.Hash);
        Assert.AreEqual(new WriteProtection("SHA-512", 100000, false), verifier.Describe());
        CollectionAssert.AreEqual(
            s_attributeOrder,
            verifier.Attributes.Select(static a => a.LocalName).ToArray());
        Assert.AreEqual("kept", verifier.Attributes[2].Value);
        Assert.IsEmpty(run.Codes, "A well-formed element reports nothing.");
    }

    [TestMethod]
    public void Read_LegacyForm_ReadsTheValuesAndKeepsEveryAttribute()
    {
        using var run = new Run();
        string xml = Element(
            ("cryptProviderType", "rsaFull"),
            ("cryptAlgorithmClass", "hash"),
            ("cryptAlgorithmType", "typeAny"),
            ("cryptAlgorithmSid", "4"),
            ("spinCount", "50000"),
            ("saltData", "gIGCg4SFhoeIiYqLjI2Ojw=="),
            ("hashData", "dsGNTMdoqNJbxh4tYL9boeGUoZE="),
            ("cryptProvider", "Microsoft Enhanced RSA and AES Cryptographic Provider"),
            ("algIdExt", "32780"),
            ("algIdExtSource", "Word"),
            ("cryptProviderTypeExt", "0x0000018"),
            ("cryptProviderTypeExtSource", "Office"));

        ModifyVerifier verifier = Read(xml, run);

        Assert.IsTrue(verifier.IsLegacyForm);
        Assert.IsTrue(verifier.IsWellFormed);
        Assert.AreEqual("SHA-1", verifier.AlgorithmName);
        Assert.AreEqual(50000u, verifier.SpinCount);
        Assert.AreEqual(new WriteProtection("SHA-1", 50000, true), verifier.Describe());
        Assert.HasCount(16, verifier.Salt);
        Assert.HasCount(20, verifier.Hash);
        Assert.HasCount(12, verifier.Attributes);
        Assert.AreEqual("Office", verifier.Attributes[11].Value);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [DataRow("1", "MD2")]
    [DataRow("2", "MD4")]
    [DataRow("3", "MD5")]
    [DataRow("4", "SHA-1")]
    [DataRow("12", "SHA-256")]
    [DataRow("13", "SHA-384")]
    [DataRow("14", "SHA-512")]
    [DataRow("99", "")]
    [DataRow("", "")]
    public void Read_LegacyForm_NamesTheAlgorithmFromTheCryptoApiIdentifier(string sid, string expected)
    {
        using var run = new Run();

        ModifyVerifier verifier = sid.Length == 0
            ? Read(Element(("spinCount", "50000")), run)
            : Read(Element(("cryptAlgorithmSid", sid), ("spinCount", "50000")), run);

        Assert.IsTrue(verifier.IsLegacyForm);
        Assert.AreEqual(expected, verifier.AlgorithmName);
    }

    [TestMethod]
    public void Read_ElementWithoutAttributes_IsALegacyFormThatStatesNothing()
    {
        using var run = new Run();

        ModifyVerifier verifier = Read(Element(), run);

        Assert.IsTrue(verifier.IsLegacyForm);
        Assert.IsNull(verifier.SpinCount);
        Assert.AreEqual(new WriteProtection(string.Empty, 0, true), verifier.Describe());
        Assert.IsEmpty(verifier.Attributes);
        Assert.IsEmpty(run.Codes, "The legacy form is judged by the task that verifies it.");
    }

    [TestMethod]
    public void Describe_ClampsAHugeSpinCountToInt32()
    {
        using var run = new Run();

        ModifyVerifier verifier = Read(IsoElement("SHA-512", "AAAA", "AAAA", "4294967295"), run);

        Assert.AreEqual(int.MaxValue, verifier.Describe().SpinCount);
        Assert.AreEqual(uint.MaxValue, verifier.SpinCount);
    }

    [TestMethod]
    public void Read_IgnoresNamespaceDeclarationsAndKeepsAnAttributeOfAnotherNamespaceWithItsPrefix()
    {
        using var run = new Run();
        string xml = "<p:modifyVerifier xmlns:p=\"" + PresentationNs + "\" xmlns:v=\"urn:vendor\" v:tag=\"x\" algorithmName=\"SHA-256\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinValue=\"1\"/>";

        ModifyVerifier verifier = Read(xml, run);

        Assert.HasCount(5, verifier.Attributes);
        Assert.AreEqual(new ModifyVerifierAttribute("v", "tag", "urn:vendor", "x"), verifier.Attributes[0]);
        Assert.AreEqual("algorithmName", verifier.Attributes[1].LocalName);
    }

    [TestMethod]
    public void Write_BothForms_ReEmitTheAttributesInTheOrderAndWithTheValuesThatWereRead()
    {
        using var run = new Run();
        string[] inputs =
        [
            Element(("hashValue", "AAAA"), ("algorithmName", "SHA-512"), ("saltValue", "BBBB"), ("spinValue", "100000"), ("extra", "a&amp;b")),
            Element(
                ("cryptProviderType", "rsaFull"),
                ("cryptAlgorithmClass", "hash"),
                ("cryptAlgorithmType", "typeAny"),
                ("cryptAlgorithmSid", "4"),
                ("spinCount", "50000"),
                ("saltData", "gIGCg4SFhoeIiYqLjI2Ojw=="),
                ("hashData", "dsGNTMdoqNJbxh4tYL9boeGUoZE="),
                ("algIdExt", "32780")),
        ];

        foreach (string input in inputs)
        {
            ModifyVerifier read = Read(input, run);
            string written = Write(read);
            ModifyVerifier again = Read(written, run);

            Assert.StartsWith("<p:modifyVerifier ", written);
            Assert.IsTrue(written.Contains(PresentationNs, StringComparison.Ordinal));
            CollectionAssert.AreEqual(read.Attributes.ToArray(), again.Attributes.ToArray(), written);
        }
    }

    [TestMethod]
    public void Write_AnAttributeOfAnotherNamespace_KeepsItsPrefix()
    {
        using var run = new Run();
        string xml = "<p:modifyVerifier xmlns:p=\"" + PresentationNs + "\" xmlns:v=\"urn:vendor\" v:tag=\"x\" algorithmName=\"SHA-256\"/>";

        string written = Write(Read(xml, run));

        Assert.Contains("v:tag=\"x\"", written);
        Assert.Contains("xmlns:v=\"urn:vendor\"", written);
    }

    // ---- verification (FR-SEC-091) -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Verify_VectorsFromAnIndependentImplementation_AcceptTheRightPasswordAndRejectTheWrongOne()
    {
        foreach (Vector vector in s_vectors)
        {
            using var run = new Run();
            ModifyVerifier verifier = Read(IsoElement(vector), run);
            using var right = SecretValue.FromChars(vector.Password);
            using var wrong = SecretValue.FromChars(vector.Wrong);

            Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(right, run.Scope), vector.Name);
            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(wrong, run.Scope), vector.Name + " wrong");
            Assert.IsEmpty(run.Codes, vector.Name);
        }
    }

    [TestMethod]
    public void ReferenceHash_ReproducesTheLiteralsOfTheIndependentProgram()
    {
        // Ties the two sources of expectation together: the loop of this class gives the Python literals, so the other tests can use either.
        foreach (Vector vector in s_vectors)
        {
            byte[] expected = Convert.FromBase64String(vector.Hash);
            byte[] actual = ReferenceHash(vector.Algorithm, Convert.FromBase64String(vector.Salt), vector.Password, vector.Spin);

            CollectionAssert.AreEqual(expected, actual, vector.Name);
        }
    }

    [TestMethod]
    public void Verify_SweepOfAlgorithmsSpinCountsAndSaltSizes_AgreesWithTheReferenceLoop()
    {
        foreach (string algorithm in new[] { "SHA-1", "SHA-256", "SHA-384", "SHA-512" })
        {
            foreach (uint spin in new uint[] { 0, 1, 2, 3, 17, 300 })
            {
                foreach (int saltSize in new[] { 1, 16, 65 })
                {
                    using var run = new Run();
                    byte[] salt = Salt(saltSize, 0xA0);
                    string xml = IsoElement(algorithm, B64(ReferenceHash(algorithm, salt, "p\u00e4ss", spin)), B64(salt), spin.ToString(System.Globalization.CultureInfo.InvariantCulture));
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
        // The password is converted to UTF-16LE in chunks of 256 characters; lengths on both sides of the edge, the empty password and a long one must all match.
        byte[] salt = Salt(16);
        foreach (int length in new[] { 0, 1, 255, 256, 257, 511, 512, 513, 1000 })
        {
            using var run = new Run();
            string password = new string('x', Math.Max(length - 1, 0)) + (length > 0 ? "\u00e9" : string.Empty);
            string xml = IsoElement("SHA-512", B64(ReferenceHash("SHA-512", salt, password, 3)), B64(salt), "3");

            Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(xml, password, run), "length " + length);
            Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(xml, password + "!", run), "length " + length + " plus one");
        }
    }

    [TestMethod]
    public void Verify_IteratorPrependedLikeAgileEncryption_IsNotAccepted()
    {
        // Document protection appends the iterator (FR-SEC-091); the agile key derivation of FR-SEC-023 prepends it. A hash built the wrong way must fail.
        byte[] salt = Salt(16);
        byte[] current = SHA512.HashData([.. salt, .. Encoding.Unicode.GetBytes("secret")]);
        for (uint i = 0; i < 5; i++)
        {
            byte[] iterator = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(iterator, i);
            current = SHA512.HashData([.. iterator, .. current]);
        }

        using var run = new Run();
        string xml = IsoElement("SHA-512", B64(current), B64(salt), "5");

        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(xml, "secret", run));
    }

    [TestMethod]
    public void Verify_IteratorIsBigEndianOrTheIteratorStartsAtOne_IsNotAccepted()
    {
        byte[] salt = Salt(16);
        byte[] bigEndian = SHA512.HashData([.. salt, .. Encoding.Unicode.GetBytes("secret")]);
        byte[] startsAtOne = bigEndian;
        for (uint i = 0; i < 4; i++)
        {
            byte[] iterator = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(iterator, i);
            bigEndian = SHA512.HashData([.. bigEndian, .. iterator]);
            byte[] shifted = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(shifted, i + 1);
            startsAtOne = SHA512.HashData([.. startsAtOne, .. shifted]);
        }

        using var run = new Run();

        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64(bigEndian), B64(salt), "4"), "secret", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64(startsAtOne), B64(salt), "4"), "secret", run));
    }

    [TestMethod]
    public void Verify_PasswordEncodedAsUtf8OrWithoutTheSalt_IsNotAccepted()
    {
        byte[] salt = Salt(16);
        byte[] utf8 = SHA512.HashData([.. salt, .. Encoding.UTF8.GetBytes("p\u00e4ss")]);
        byte[] unsalted = SHA512.HashData(Encoding.Unicode.GetBytes("p\u00e4ss"));

        using var run = new Run();

        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64(utf8), B64(salt), "0"), "p\u00e4ss", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64(unsalted), B64(salt), "0"), "p\u00e4ss", run));
    }

    [TestMethod]
    public void Verify_AbsentSpinValue_CountsAsNoIteration()
    {
        byte[] salt = Salt(16);
        using var run = new Run();
        string xml = IsoElement("SHA-256", B64(ReferenceHash("SHA-256", salt, "pw", 0)), B64(salt), spin: null);

        ModifyVerifier verifier = Read(xml, run);

        Assert.IsNull(verifier.SpinCount);
        Assert.AreEqual(0, verifier.Describe().SpinCount);
        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(xml, "pw", run));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Verify_StoredHashOfAnotherLength_IsRejected()
    {
        byte[] salt = Salt(16);
        byte[] hash = ReferenceHash("SHA-512", salt, "pw", 2);
        using var run = new Run();

        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(IsoElement("SHA-512", B64(hash), B64(salt), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64(hash[..63]), B64(salt), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-512", B64([.. hash, 0]), B64(salt), "2"), "pw", run));
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(IsoElement("SHA-256", B64(hash), B64(salt), "2"), "pw", run), "The name decides the algorithm, not the length.");
    }

    [TestMethod]
    public void Verify_SameDocumentManyTimes_GivesTheSameAnswer()
    {
        Vector vector = s_vectors[1];
        using var run = new Run();
        ModifyVerifier verifier = Read(IsoElement(vector), run);
        using var right = SecretValue.FromChars(vector.Password);
        using var wrong = SecretValue.FromChars(vector.Wrong);

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(right, run.Scope));
            Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(wrong, run.Scope));
        }
    }

    // ---- unsupported algorithms and the legacy form (PS3211) -------------------------------------------------------------------------

    [TestMethod]
    public void Verify_UnsupportedAlgorithmName_ReportsPs3211AndIsNotVerifiable()
    {
        foreach (string name in s_unsupportedNames)
        {
            using var run = new Run();
            string xml = IsoElement(name, "AAAA", "AAAA", "1");

            WriteProtectionCheck check = Verify(xml, "secret", run);

            Assert.AreEqual(WriteProtectionCheck.NotVerifiable, check, "'" + name + "'");
            CollectionAssert.AreEqual(s_ps3211, run.Codes, "'" + name + "'");
            Assert.AreEqual("/ppt/presentation.xml", run.Sink.Diagnostics[0].Location?.PartName);
            Assert.IsFalse(run.Sink.Diagnostics[0].Message.Contains("secret", StringComparison.Ordinal), "A diagnostic never carries the password.");
        }
    }

    [TestMethod]
    public void Verify_UnsupportedAlgorithm_StillDescribesAndPreservesTheProtection()
    {
        using var run = new Run();
        string xml = IsoElement("WHIRLPOOL", "AAAA", "AAAA", "100000");

        ModifyVerifier verifier = Read(xml, run);

        Assert.AreEqual(new WriteProtection("WHIRLPOOL", 100000, false), verifier.Describe());
        Assert.Contains("algorithmName=\"WHIRLPOOL\"", Write(verifier));
        Assert.IsEmpty(run.Codes, "Reading does not report; verifying does.");
    }

    [TestMethod]
    public void Verify_UnsupportedAlgorithmAskedTwice_IsReportedOnce()
    {
        using var run = new Run();
        ModifyVerifier verifier = Read(IsoElement("MD5", "AAAA", "AAAA", "1"), run);
        using var secret = SecretValue.FromChars("x");

        _ = verifier.Verify(secret, run.Scope);
        _ = verifier.Verify(secret, run.Scope);

        CollectionAssert.AreEqual(s_ps3211, run.Codes);
    }

    [TestMethod]
    public void Verify_LegacyForm_GoesToTheLegacyAlgorithm()
    {
        // The vectors of the legacy form are in LegacyModifyVerifierTests (T32.04.02); here only the dispatch: a hash that does not belong to the password is rejected,
        // and a legacy hash that cannot be computed (MD4, sid 2) is preserved unverified.
        string Legacy(string sid)
        {
            return Element(
                ("cryptProviderType", "rsaFull"),
                ("cryptAlgorithmClass", "hash"),
                ("cryptAlgorithmType", "typeAny"),
                ("cryptAlgorithmSid", sid),
                ("spinCount", "50000"),
                ("saltData", "gIGCg4SFhoeIiYqLjI2Ojw=="),
                ("hashData", "dsGNTMdoqNJbxh4tYL9boeGUoZE="));
        }

        using var rejected = new Run();
        Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(Legacy("4"), "Password1234_", rejected));
        Assert.IsEmpty(rejected.Codes);

        using var unverifiable = new Run();
        Assert.AreEqual(WriteProtectionCheck.NotVerifiable, Verify(Legacy("2"), "Password1234_", unverifiable));
        CollectionAssert.AreEqual(s_ps3211, unverifiable.Codes);
    }

    // ---- damaged values ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnusableValue_IsReportedOnceAndNoPasswordMatches()
    {
        string good = "AAECAwQFBgcICQoLDA0ODw==";
        string[] elements =
        [
            IsoElement("SHA-512", "not base64!", good, "10"),
            IsoElement("SHA-512", good, "not base64!", "10"),
            IsoElement("SHA-512", string.Empty, good, "10"),
            IsoElement("SHA-512", good, string.Empty, "10"),
            IsoElement("SHA-512", good, good, "ten"),
            IsoElement("SHA-512", good, good, "-1"),
            IsoElement("SHA-512", good, good, "4294967296"),
            Element(("algorithmName", "SHA-512"), ("saltValue", good), ("spinValue", "10")),
            Element(("algorithmName", "SHA-512"), ("hashValue", good), ("spinValue", "10")),
        ];

        foreach (string xml in elements)
        {
            using var run = new Run();
            ModifyVerifier verifier = Read(xml, run);

            Assert.IsFalse(verifier.IsWellFormed, xml);
            CollectionAssert.AreEqual(s_ps2308, run.Codes, xml);
            using var second = new Run();
            Assert.AreEqual(WriteProtectionCheck.Rejected, Verify(xml, "anything", second), xml);
        }
    }

    [TestMethod]
    public void Read_ValuesLongerThanTheirLimits_AreNotDecoded()
    {
        using var run = new Run();
        string longHash = Convert.ToBase64String(new byte[ModifyVerifier.MaxStoredHashBytes + 1]);
        string longSalt = Convert.ToBase64String(new byte[ModifyVerifier.MaxSaltBytes + 1]);
        string maxHash = Convert.ToBase64String(new byte[ModifyVerifier.MaxStoredHashBytes]);
        string maxSalt = Convert.ToBase64String(new byte[ModifyVerifier.MaxSaltBytes]);

        Assert.IsFalse(Read(IsoElement("SHA-512", longHash, "AAAA", "1"), run).IsWellFormed);
        Assert.IsFalse(Read(IsoElement("SHA-512", "AAAA", longSalt, "1"), run).IsWellFormed);
        Assert.IsTrue(Read(IsoElement("SHA-512", maxHash, maxSalt, "1"), run).IsWellFormed);
    }

    [TestMethod]
    public void Read_TheReaderIsLeftOnTheElementAndMayBeSkipped()
    {
        using var run = new Run();
        string xml = "<p:presentation xmlns:p=\"" + PresentationNs + "\"><p:modifyVerifier algorithmName=\"SHA-512\" hashValue=\"AAAA\" saltValue=\"AAAA\" spinValue=\"1\"/><p:extLst/></p:presentation>";
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        Assert.IsTrue(reader.ReadToDescendant("modifyVerifier", PresentationNs));

        var verifier = ModifyVerifier.Read(reader, run.Scope);

        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("modifyVerifier", reader.LocalName);
        Assert.IsNull(verifier.PartName);
        reader.Skip();
        Assert.AreEqual("extLst", reader.LocalName);
    }

    [TestMethod]
    public void Read_NotOnAnElement_IsAnArgumentError()
    {
        using var run = new Run();
        using var reader = XmlReader.Create(new StringReader("<a/>"), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });

        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.Read(reader, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ModifyVerifier.Read(null!, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.FromAttributes(default, run.Scope));
    }

    // ---- limits, cancellation, secrets (FR-SEC-230, FR-SEC-232) --------------------------------------------------------------------------

    [TestMethod]
    public void Verify_SpinCountBeyondTheLimit_FailsBeforeHashing()
    {
        using var run = new Run();
        var stopwatch = Stopwatch.StartNew();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Verify(IsoElement("SHA-512", "AAAA", "AAAA", "4294967295"), "pw", run));

        Assert.AreEqual(LimitIds.MaxEncryptionSpinCount, exception.LimitId);
        Assert.IsLessThan(2000, stopwatch.ElapsedMilliseconds, "A spin-count bomb must not be iterated.");
        Assert.Contains("PS0511", run.Codes);
    }

    [TestMethod]
    public void Verify_SpinCountAtTheLimit_IsVerified()
    {
        byte[] salt = Salt(16);
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 40 });

        Assert.AreEqual(WriteProtectionCheck.Accepted, Verify(IsoElement("SHA-512", B64(ReferenceHash("SHA-512", salt, "pw", 40)), B64(salt), "40"), "pw", run));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Verify(IsoElement("SHA-512", B64(ReferenceHash("SHA-512", salt, "pw", 41)), B64(salt), "41"), "pw", run));
    }

    [TestMethod]
    public void Verify_Cancelled_StopsWithOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation: cancellation.Token);
        ModifyVerifier verifier = Read(IsoElement(s_vectors[0]), run);
        using var secret = SecretValue.FromChars(s_vectors[0].Password);
        cancellation.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => verifier.Verify(secret, run.Scope));
    }

    [TestMethod]
    public void Verify_DisposedPassword_IsRefused()
    {
        using var run = new Run();
        ModifyVerifier verifier = Read(IsoElement(s_vectors[0]), run);
        var secret = SecretValue.FromChars("pw");
        secret.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => verifier.Verify(secret, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => verifier.Verify(null!, run.Scope));
    }

    [TestMethod]
    public void ComputeIsoHash_RejectsAShortDestinationAndAnUnsupportedHash()
    {
        using var run = new Run();
        byte[] salt = Salt(16);

        _ = Assert.ThrowsExactly<ArgumentException>(
            () => ModifyVerifier.ComputeIsoHash(EncryptionHashAlgorithm.Sha512, salt, "pw", 1, run.Scope, new byte[63]));
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => ModifyVerifier.ComputeIsoHash(EncryptionHashAlgorithm.Md5, salt, "pw", 1, run.Scope, new byte[64]));
    }

    [TestMethod]
    public void ComputeIsoHash_GivesTheSizeOfTheHashAndTheReferenceValue()
    {
        using var run = new Run();
        byte[] salt = Salt(16);
        (EncryptionHashAlgorithm Hash, string Name, int Size)[] cases =
        [
            (EncryptionHashAlgorithm.Sha1, "SHA-1", 20),
            (EncryptionHashAlgorithm.Sha256, "SHA-256", 32),
            (EncryptionHashAlgorithm.Sha384, "SHA-384", 48),
            (EncryptionHashAlgorithm.Sha512, "SHA-512", 64),
        ];

        foreach ((EncryptionHashAlgorithm hash, string name, int size) in cases)
        {
            byte[] destination = new byte[64];

            int written = ModifyVerifier.ComputeIsoHash(hash, salt, "pw", 7, run.Scope, destination);

            Assert.AreEqual(size, written, name);
            CollectionAssert.AreEqual(ReferenceHash(name, salt, "pw", 7), destination[..written], name);
            Assert.AreEqual(hash, ModifyVerifier.ParseHashName(name), name);
            Assert.AreEqual(name, ModifyVerifier.NameOf(hash));
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => ModifyVerifier.NameOf(EncryptionHashAlgorithm.Md5));
    }

    [TestMethod]
    public void Describe_AndTheAttributesCarryNeitherTheHashNorThePassword()
    {
        // WriteProtection is what Inspect shows: algorithm, spin count and form only.
        using var run = new Run();
        Vector vector = s_vectors[0];

        string text = Read(IsoElement(vector), run).Describe().ToString();

        Assert.IsFalse(text.Contains(vector.Hash, StringComparison.Ordinal));
        Assert.IsFalse(text.Contains(vector.Salt, StringComparison.Ordinal));
        Assert.IsFalse(text.Contains(vector.Password, StringComparison.Ordinal));
    }

    [TestMethod]
    public void FromAttributes_GivesTheSameResultAsReading()
    {
        using var run = new Run();
        ImmutableArray<ModifyVerifierAttribute> attributes =
        [
            new ModifyVerifierAttribute(string.Empty, "algorithmName", string.Empty, "SHA-512"),
            new ModifyVerifierAttribute(string.Empty, "hashValue", string.Empty, s_vectors[0].Hash),
            new ModifyVerifierAttribute(string.Empty, "saltValue", string.Empty, s_vectors[0].Salt),
            new ModifyVerifierAttribute(string.Empty, "spinValue", string.Empty, "100000"),
        ];

        var verifier = ModifyVerifier.FromAttributes(attributes, run.Scope, "/ppt/presentation.xml");
        using var secret = SecretValue.FromChars(s_vectors[0].Password);

        Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(secret, run.Scope));
        Assert.AreEqual("/ppt/presentation.xml", verifier.PartName);
    }
}
