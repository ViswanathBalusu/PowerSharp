// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the save of a presentation with a password (T21.14.02, FR-PPTX-008): the finished package is encrypted with the settings of the presentation, and no plain byte reaches the output or a
/// file that the policy of the blob store does not allow.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-008")]
[Requirement("FR-SEC-008")]
public sealed class EncryptedSaveTests
{
    private const string Password = "Test-Password-1";

    private static readonly EncryptionSettings s_fast = new() { SpinCount = 10_000 };

    [TestMethod]
    [Requirement("FR-SEC-056")]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Ppsm)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Potm)]
    public async Task Save_WithPassword_EncryptsThePackageOfThePlainSave(DocumentFormat format)
    {
        byte[] source = new RepairDeck().Build().Build();
        using var plain = Presentation.Load(source);
        using var secret = Presentation.Load(source);
        Set(secret, Password, s_fast);
        byte[] expected = Save(plain, format);

        byte[] saved = Save(secret, format);
        using var stream = new MemoryStream();
        await secret.SaveAsync(TestStreams.NonSeekable(stream), format);

        // Setting a password marks the presentation part as changed, so it is written again; every other entry is that of the plain save.
        foreach (byte[] encrypted in (byte[][])[saved, stream.ToArray()])
        {
            IsEncrypted(encrypted);
            var before = PptxPropertyDeck.Entries(expected).ToDictionary(static e => e.Name, static e => e.Crc);
            var after = PptxPropertyDeck.Entries(Decrypt(encrypted)).ToDictionary(static e => e.Name, static e => e.Crc);
            CollectionAssert.AreEquivalent(before.Keys, after.Keys);
            foreach ((string name, uint crc) in before.Where(static e => !e.Key.Contains("presentation.xml", StringComparison.Ordinal)))
            {
                Assert.AreEqual(crc, after[name], name);
            }

            using Presentation loaded = Load(encrypted);
            Assert.AreEqual(format, loaded.SourceFormat);
            Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(encrypted));
        }
    }

    [TestMethod]
    public void Save_ToAPath_ReplacesTheFileWithTheEncryptedOne()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        string path = Path.Combine(folder.FullName, "deck.pptx");
        try
        {
            using (var presentation = Presentation.Load(new RepairDeck().Build().Build()))
            {
                Set(presentation, Password, s_fast);
                presentation.Save(path);
            }

            // The file that is replaced is the source.
            using (var again = Presentation.Load(path, Options(Password)))
            {
                again.Slides[0].Name = "Changed";
                again.Save(path);
            }

            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(folder.FullName));
            IsEncrypted(File.ReadAllBytes(path));
            using var result = Presentation.Load(path, Options(Password));
            Assert.AreEqual("Changed", result.Slides[0].Name);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void Save_LoadedAgile_KeepsTheParametersWithFreshValues()
    {
        var settings = new EncryptionSettings { SpinCount = 12_345, KeyBits = 128, Hash = HashAlgorithmName.SHA256 };
        using var first = Presentation.Create();
        Set(first, Password, settings);
        byte[] encrypted = Save(first);

        using Presentation loaded = Load(encrypted);
        byte[] one = Save(loaded);
        byte[] two = Save(loaded);

        CollectionAssert.AreNotEqual(one, two, "The salts and keys are drawn at every save.");
        using Presentation result = Load(one);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 128, "SHA256", 12_345, HasIntegrity: true), result.Security.Encryption);
    }

    [TestMethod]
    [Requirement("FR-SEC-054")]
    public void Save_LoadedStandard_StaysStandardAndSaysSo()
    {
        using var first = Presentation.Create();
        Set(first, Password, new EncryptionSettings { Kind = EncryptionKind.Standard });
        using Presentation loaded = Load(Save(first));
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();

        loaded.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS3201"));
        using Presentation result = Load(output.ToArray());
        Assert.AreEqual(EncryptionKind.Standard, result.Security.Encryption?.Kind);
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(128)]
    public void Save_LoadedFromAnRc4Ppt_IsAgileWithTheDefaultParameters(int bits)
    {
        using var presentation = Presentation.Create();
        using (var password = SecretValue.FromChars(Password))
        {
            // What the reader of an encrypted PPT records.
            presentation.Security.RecordLoaded(new EncryptionInfo(EncryptionKind.Rc4CryptoApi, "RC4", bits, "SHA1", 50_000, HasIntegrity: false), password);
        }

        byte[] saved = Save(presentation);

        IsEncrypted(saved);
        using Presentation result = Load(saved);
        Assert.AreEqual(new EncryptionInfo(EncryptionKind.Agile, "AES-CBC", 256, "SHA512", 100_000, HasIntegrity: true), result.Security.Encryption);
    }

    [TestMethod]
    [Requirement("FR-SEC-058")]
    public void Save_AfterTheCallerChangedThePassword_FollowsTheChange()
    {
        using var first = Presentation.Create();
        Set(first, Password, s_fast);
        using Presentation loaded = Load(Save(first));

        Set(loaded, "another", null);
        byte[] changed = Save(loaded);
        loaded.Security.RemovePassword();
        byte[] plain = Save(loaded);

        Assert.ThrowsExactly<InvalidPasswordException>(() => Load(changed));
        using var other = Presentation.Load(changed, Options("another"));
        Assert.AreEqual(10_000, other.Security.Encryption?.SpinCount);
        CollectionAssert.AreEqual("PK"u8.ToArray(), plain[..2]);
    }

    [TestMethod]
    [Requirement("FR-SEC-164")]
    public void Save_WithAQueuedSignature_SignsThenEncrypts()
    {
        using var presentation = Presentation.Create();
        Set(presentation, Password, s_fast);
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        byte[] saved = Save(presentation);

        IsEncrypted(saved);
        Assert.IsTrue(PptxPropertyDeck.Entries(Decrypt(saved)).Any(static e => e.Name.StartsWith("_xmlsignatures/sig", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-SEC-009")]
    public void Save_WithoutRoomInMemoryOrFiles_FailsBeforeTheOutput()
    {
        using var first = Presentation.Load(new RepairDeck().Build().Build());
        Set(first, Password, s_fast);
        byte[] encrypted = Save(first);
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        try
        {
            BlobStoreOptions files = new() { MaxInMemoryBytes = 0, TemporaryDirectory = folder.FullName };
            using (var allowed = Presentation.Load(new MemoryStream(encrypted), Options(Password) with { Blobs = files }))
            {
                IsEncrypted(Save(allowed));
            }

            Assert.IsEmpty(folder.GetFiles("*", SearchOption.AllDirectories), "The plain files are deleted.");

            // The decrypted package fits in memory, a second copy of it does not.
            long room = Decrypt(encrypted).Length + 1000;
            using var refused = Presentation.Load(new MemoryStream(encrypted), Options(Password) with { Blobs = new BlobStoreOptions { MaxInMemoryBytes = room, AllowTemporaryFiles = false } });
            refused.Slides[0].Name = new string([.. Enumerable.Range(0, 20_000).Select(static i => (char)(0x4E00 + (i * 7919 % 20_000)))]);
            using var output = new MemoryStream();
            ResourceLimitExceededException failure = Assert.ThrowsExactly<ResourceLimitExceededException>(() => refused.Save(output, DocumentFormat.Pptx));
            Assert.AreEqual("PS0511", failure.Code.Value);
            Assert.AreEqual(0L, output.Length);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-009")]
    [DataRow(0L)]
    [DataRow(100_000L)]
    [DataRow(10_000_000L)]
    public void Spool_GivesBackWhatWasWritten(long inMemory)
    {
        byte[] data = new byte[300_001];
        new Random(1).NextBytes(data);
        using var store = new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = inMemory });
        using var spool = new PackageSpool(store);
        for (int at = 0, step = 1; at < data.Length; at += step, step = (step * 3 % 70_001) + 1)
        {
            step = Math.Min(step, data.Length - at);
            spool.Write(data.AsSpan(at, step));
        }

        Assert.AreEqual(inMemory < data.Length, spool.IsInFile);
        using Stream one = spool.OpenRead();
        using Stream two = spool.OpenRead();
        two.Position = 150_000;
        byte[] whole = new byte[data.Length];
        one.ReadExactly(whole);
        byte[] tail = new byte[data.Length - 150_000];
        two.ReadExactly(tail);

        CollectionAssert.AreEqual(data, whole);
        CollectionAssert.AreEqual(data[150_000..], tail);
        Assert.AreEqual(-1, one.ReadByte());
        Assert.AreEqual(data.Length, spool.Length);
    }

    internal static LoadOptions Options(string password)
    {
        return new LoadOptions { Password = SecretValue.FromChars(password) };
    }

    internal static byte[] Decrypt(byte[] encrypted)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var blobs = new BlobStore();
        using DecryptedPackage package = EncryptedPackageOpener.TryDecrypt(new MemoryStream(encrypted), Options(Password), DocumentFormat.Pptx, blobs, scope)!;
        using Stream stream = blobs.Get(package.Package).OpenRead();
        byte[] plain = new byte[stream.Length];
        stream.ReadExactly(plain);
        return plain;
    }

    internal static byte[] Save(Presentation presentation, DocumentFormat format = DocumentFormat.Pptx)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    internal static void Set(Presentation presentation, string text, EncryptionSettings? settings)
    {
        using var password = SecretValue.FromChars(text);
        presentation.Security.SetPassword(password, settings);
    }

    internal static void IsEncrypted(byte[] file)
    {
        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, file[..8]);
        Assert.AreEqual(-1, file.AsSpan().IndexOf("ppt/presentation.xml"u8), "A name of the package is readable.");
    }

    private static Presentation Load(byte[] encrypted)
    {
        return Presentation.Load(new MemoryStream(encrypted), Options(Password));
    }
}
