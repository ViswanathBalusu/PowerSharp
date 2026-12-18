// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Protection;

/// <summary>
/// Tests of <see cref="WriteProtectionWriter"/>, <see cref="WriteProtectionSettings"/> and the write-protection members of <see cref="SecuritySettings"/>
/// (T32.04.03, FR-SEC-093, FR-SEC-094, SR-SEC-007). The expected hash of the fixed-salt case is a literal of a separate Python program (hashlib; H0 =
/// H(salt || UTF-16LE password), Hn = H(Hn-1 || iterator as 32-bit little-endian)); the other expectations come from a plain loop in this class. PowerPoint is not
/// available here, so "PowerPoint accepts the password" is not tested; the interop job of the backlog does it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-093")]
[Requirement("FR-SEC-094")]
[Requirement("SR-SEC-007")]
public sealed class WriteProtectionWriterTests
{
    // The vector of ModifyVerifierTests: password, salt 00..0F, SHA-512, 100,000 iterations (Python 3.11, hashlib).
    private const string VectorPassword = "Pa55w0rd-\u00dcn\u00efcode";
    private const string VectorSalt = "AAECAwQFBgcICQoLDA0ODw==";
    private const string VectorHash = "wNAuRbIdSDNLhCbW7uE/PLaypktRKvUY/27s0XomTbKfBMIX2UVwONFNV5N8uC3QbhGLxnVLXk8OCU7pmihJkg==";

    private static readonly string[] s_attributeOrder = ["algorithmName", "hashValue", "saltValue", "spinValue"];
    private static readonly int[] s_spinCounts = [1, 2, 17, 5000];

    private sealed class FixedRandom(byte[] bytes) : IRandomSource
    {
        public int Requests { get; private set; }

        public void Fill(Span<byte> destination)
        {
            Requests++;
            bytes.AsSpan(0, destination.Length).CopyTo(destination);
        }
    }

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static string Attribute(ModifyVerifier verifier, string name)
    {
        return verifier.Attributes.Single(a => a.LocalName == name).Value;
    }

#pragma warning disable CA5350 // SHA-1 is one of the four hashes of FR-SEC-091.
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

    private static byte[] ReferenceHash(string algorithm, byte[] salt, string password, int spin)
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

    private static string Write(ModifyVerifier verifier)
    {
        var text = new StringWriter();
        using (var writer = XmlWriter.Create(text, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            verifier.Write(writer);
        }

        return text.ToString();
    }

    // ---- the verifier that is made (FR-SEC-093, SR-SEC-007) ----------------------------------------------------------------------

    [TestMethod]
    public void Create_WithTheDefaults_WritesTheIsoFormWithSha512AndTheLiteralsOfTheIndependentProgram()
    {
        using var run = new Run();
        var random = new FixedRandom(Enumerable.Range(0, 16).Select(static i => (byte)i).ToArray());
        using var password = SecretValue.FromChars(VectorPassword);

        ModifyVerifier verifier = WriteProtectionWriter.Create(password, new WriteProtectionSettings(), random, run.Scope, "/ppt/presentation.xml");

        CollectionAssert.AreEqual(
            s_attributeOrder,
            verifier.Attributes.Select(static a => a.LocalName).ToArray());
        Assert.AreEqual("SHA-512", Attribute(verifier, "algorithmName"));
        Assert.AreEqual(VectorHash, Attribute(verifier, "hashValue"));
        Assert.AreEqual(VectorSalt, Attribute(verifier, "saltValue"));
        Assert.AreEqual("100000", Attribute(verifier, "spinValue"));
        Assert.IsFalse(verifier.IsLegacyForm);
        Assert.IsTrue(verifier.IsWellFormed);
        Assert.AreEqual(new WriteProtection("SHA-512", 100000, false), verifier.Describe());
        Assert.AreEqual(1, random.Requests);
        Assert.AreEqual("/ppt/presentation.xml", verifier.PartName);
    }

    [TestMethod]
    public void Create_EveryHashAndSpinCount_AgreesWithTheReferenceLoopAndVerifies()
    {
        (HashAlgorithmName Hash, string Name)[] hashes =
        [
            (HashAlgorithmName.SHA1, "SHA-1"),
            (HashAlgorithmName.SHA256, "SHA-256"),
            (HashAlgorithmName.SHA384, "SHA-384"),
            (HashAlgorithmName.SHA512, "SHA-512"),
        ];
        byte[] saltBytes = Enumerable.Range(0x40, 16).Select(static i => (byte)i).ToArray();

        foreach ((HashAlgorithmName hash, string name) in hashes)
        {
            foreach (int spin in s_spinCounts)
            {
                using var run = new Run();
                using var password = SecretValue.FromChars("p\u00e4ss w\u00f6rd");

                ModifyVerifier verifier = WriteProtectionWriter.Create(
                    password, new WriteProtectionSettings { Hash = hash, SpinCount = spin }, new FixedRandom(saltBytes), run.Scope);

                Assert.AreEqual(name, Attribute(verifier, "algorithmName"));
                Assert.AreEqual(Convert.ToBase64String(ReferenceHash(name, saltBytes, "p\u00e4ss w\u00f6rd", spin)), Attribute(verifier, "hashValue"), name + "/" + spin);
                Assert.AreEqual(spin.ToString(System.Globalization.CultureInfo.InvariantCulture), Attribute(verifier, "spinValue"));
                Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(password, run.Scope), name + "/" + spin);
                using var wrong = SecretValue.FromChars("p\u00e4ss w\u00f6rd!");
                Assert.AreEqual(WriteProtectionCheck.Rejected, verifier.Verify(wrong, run.Scope), name + "/" + spin + " wrong");
            }
        }
    }

    [TestMethod]
    public void Create_WithTheSystemSource_DrawsANewSixteenByteSaltEachTime()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars("same password");
        var salts = new HashSet<string>(StringComparer.Ordinal);
        var hashes = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < 8; i++)
        {
            ModifyVerifier verifier = WriteProtectionWriter.Create(password, new WriteProtectionSettings { SpinCount = 10 }, RandomSource.System, run.Scope);
            Assert.HasCount(16, verifier.Salt);
            _ = salts.Add(Attribute(verifier, "saltValue"));
            _ = hashes.Add(Attribute(verifier, "hashValue"));
            Assert.AreEqual(WriteProtectionCheck.Accepted, verifier.Verify(password, run.Scope));
        }

        Assert.HasCount(8, salts, "Every call draws a fresh salt.");
        Assert.HasCount(8, hashes, "Another salt gives another hash for the same password.");
    }

    [TestMethod]
    public void Create_WithTheDeterministicSource_IsReproducible()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars("pw");
        var settings = new WriteProtectionSettings { SpinCount = 3 };

        ModifyVerifier first = WriteProtectionWriter.Create(password, settings, RandomSource.CreateDeterministic(42), run.Scope);
        ModifyVerifier second = WriteProtectionWriter.Create(password, settings, RandomSource.CreateDeterministic(42), run.Scope);
        ModifyVerifier other = WriteProtectionWriter.Create(password, settings, RandomSource.CreateDeterministic(43), run.Scope);

        Assert.AreEqual(Write(first), Write(second));
        Assert.AreNotEqual(Write(first), Write(other));
    }

    [TestMethod]
    public void Write_TheMadeVerifier_ReadsBackToTheSameAttributesAndVerifies()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars("round trip");
        ModifyVerifier made = WriteProtectionWriter.Create(password, new WriteProtectionSettings { SpinCount = 50 }, RandomSource.System, run.Scope);

        string xml = Write(made);
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        _ = reader.MoveToContent();
        var read = ModifyVerifier.Read(reader, run.Scope);

        CollectionAssert.AreEqual(made.Attributes.ToArray(), read.Attributes.ToArray());
        Assert.AreEqual(WriteProtectionCheck.Accepted, read.Verify(password, run.Scope));
        Assert.StartsWith("<p:modifyVerifier algorithmName=\"SHA-512\" hashValue=\"", xml);
    }

    [TestMethod]
    public void Create_RefusesBadArgumentsWithoutDrawingRandomness()
    {
        using var run = new Run();
        var random = new FixedRandom(new byte[16]);
        using var good = SecretValue.FromChars("pw");
        var disposed = SecretValue.FromChars("pw");
        disposed.Dispose();
        using var empty = SecretValue.FromChars(string.Empty);
        using var tooLong = SecretValue.FromChars(new string('x', 256));
        using var longest = SecretValue.FromChars(new string('x', 255));

        _ = Assert.ThrowsExactly<ArgumentException>(() => WriteProtectionWriter.Create(empty, new WriteProtectionSettings(), random, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => WriteProtectionWriter.Create(tooLong, new WriteProtectionSettings(), random, run.Scope));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => WriteProtectionWriter.Create(disposed, new WriteProtectionSettings(), random, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WriteProtectionWriter.Create(null!, new WriteProtectionSettings(), random, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WriteProtectionWriter.Create(good, null!, random, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WriteProtectionWriter.Create(good, new WriteProtectionSettings(), null!, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => WriteProtectionWriter.Create(good, new WriteProtectionSettings(), random, null!));
        Assert.AreEqual(0, random.Requests);

        _ = WriteProtectionWriter.Create(longest, new WriteProtectionSettings { SpinCount = 1 }, random, run.Scope);
        Assert.AreEqual(1, random.Requests);
    }

    [TestMethod]
    public void Create_SpinCountAboveTheLimitOfTheScope_IsRefused()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 100 });
        using var password = SecretValue.FromChars("pw");

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => WriteProtectionWriter.Create(password, new WriteProtectionSettings { SpinCount = 101 }, RandomSource.System, run.Scope));
        _ = WriteProtectionWriter.Create(password, new WriteProtectionSettings { SpinCount = 100 }, RandomSource.System, run.Scope);
    }

    // ---- the settings record -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WriteProtectionSettings_DefaultsAndValidation()
    {
        var defaults = new WriteProtectionSettings();

        Assert.AreEqual(HashAlgorithmName.SHA512, defaults.Hash);
        Assert.AreEqual(100_000, defaults.SpinCount);
        defaults.Validate();
        Assert.AreEqual(new WriteProtectionSettings(), defaults);
        Assert.AreEqual(new WriteProtectionSettings { SpinCount = 7 }, defaults with { SpinCount = 7 });
        Assert.AreEqual(HashAlgorithmName.SHA256, (defaults with { Hash = new HashAlgorithmName("sha256") }).Hash, "Names are compared without regard to case.");

        ArgumentException spin = Assert.ThrowsExactly<ArgumentException>(() => _ = defaults with { SpinCount = 0 });
        Assert.AreEqual("SpinCount", spin.ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = defaults with { SpinCount = 10_000_001 });
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = defaults with { SpinCount = -5 });
        ArgumentException hash = Assert.ThrowsExactly<ArgumentException>(() => _ = defaults with { Hash = HashAlgorithmName.MD5 });
        Assert.AreEqual("Hash", hash.ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => _ = defaults with { Hash = default });
        Assert.AreEqual(1, (defaults with { SpinCount = 1 }).SpinCount);
        Assert.AreEqual(10_000_000, (defaults with { SpinCount = 10_000_000 }).SpinCount);
    }

    // ---- the settings of a presentation (FR-SEC-093, FR-SEC-094) ---------------------------------------------------------------------

    [TestMethod]
    public void SetWriteProtection_ThenVerifyAndRemove_RoundTripsInTheModel()
    {
        using var presentation = new Presentation();
        SecuritySettings security = presentation.Security;
        using var password = SecretValue.FromChars("password to modify");
        using var wrong = SecretValue.FromChars("password to modifY");

        Assert.IsNull(security.WriteProtection);
        Assert.IsFalse(security.VerifyWriteProtectionPassword(password), "Without protection no password is accepted.");

        security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 200 });

        Assert.AreEqual(new WriteProtection("SHA-512", 200, false), security.WriteProtection);
        Assert.IsTrue(security.VerifyWriteProtectionPassword(password));
        Assert.IsFalse(security.VerifyWriteProtectionPassword(wrong));

        security.RemoveWriteProtection();

        Assert.IsNull(security.WriteProtection);
        Assert.IsFalse(security.VerifyWriteProtectionPassword(password));
        security.RemoveWriteProtection();
        Assert.IsNull(security.WriteProtection);
    }

    [TestMethod]
    public void SetWriteProtection_Again_ReplacesTheProtectionAndTheSalt()
    {
        using var presentation = new Presentation();
        SecuritySettings security = presentation.Security;
        using var first = SecretValue.FromChars("first");
        using var second = SecretValue.FromChars("second");

        security.SetWriteProtection(first, new WriteProtectionSettings { Hash = HashAlgorithmName.SHA1, SpinCount = 10 });
        string saltBefore = Convert.ToBase64String(security.WriteProtectionVerifier!.Salt.AsSpan());
        security.SetWriteProtection(second);

        Assert.AreEqual(new WriteProtection("SHA-512", 100_000, false), security.WriteProtection);
        Assert.IsFalse(security.VerifyWriteProtectionPassword(first));
        Assert.IsTrue(security.VerifyWriteProtectionPassword(second));
        Assert.AreNotEqual(saltBefore, Convert.ToBase64String(security.WriteProtectionVerifier.Salt.AsSpan()));
    }

    [TestMethod]
    public void SetWriteProtection_BadArguments_ChangeNothing()
    {
        using var presentation = new Presentation();
        SecuritySettings security = presentation.Security;
        using var good = SecretValue.FromChars("good");
        using var empty = SecretValue.FromChars(string.Empty);
        var disposed = SecretValue.FromChars("x");
        disposed.Dispose();
        security.SetWriteProtection(good, new WriteProtectionSettings { SpinCount = 5 });
        ModifyVerifier before = security.WriteProtectionVerifier!;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => security.SetWriteProtection(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => security.SetWriteProtection(empty));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => security.SetWriteProtection(disposed));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => security.VerifyWriteProtectionPassword(null!));

        Assert.AreSame(before, security.WriteProtectionVerifier);
        Assert.IsTrue(security.VerifyWriteProtectionPassword(good));
    }

    [TestMethod]
    public void SetWriteProtection_DoesNotRestrictOwnEditing()
    {
        // FR-SEC-094: the protection is information; the model stays editable, and a write-protected presentation takes the same edits as another.
        using var presentation = new Presentation();
        using var password = SecretValue.FromChars("locked");
        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 1 });

        presentation.Settings.RightToLeft = true;
        presentation.Settings.EmbedTrueTypeFonts = true;

        Assert.AreEqual(true, presentation.Settings.RightToLeft);
        Assert.AreEqual(true, presentation.Settings.EmbedTrueTypeFonts);
        Assert.IsNotNull(presentation.Security.WriteProtection);
    }

    [TestMethod]
    public void SetWriteProtection_AndRemove_ReportAChangeOfTheModel()
    {
        using var presentation = new Presentation();
        using var password = SecretValue.FromChars("pw");
        long version = presentation.Version;

        presentation.Security.SetWriteProtection(password, new WriteProtectionSettings { SpinCount = 1 });
        long afterSet = presentation.Version;
        presentation.Security.RemoveWriteProtection();
        long afterRemove = presentation.Version;
        presentation.Security.RemoveWriteProtection();

        Assert.IsGreaterThan(version, afterSet);
        Assert.IsGreaterThan(afterSet, afterRemove);
        Assert.AreEqual(afterRemove, presentation.Version, "Removing what is not there is no change.");
    }
}
