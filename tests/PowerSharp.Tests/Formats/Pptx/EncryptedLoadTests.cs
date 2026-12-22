// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Security.Interop;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the load of encrypted PPTX files (T21.14.01, FR-PPTX-008): the compound file is unlocked with the password, decrypted into the blob store and read as the
/// package it holds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-008")]
public sealed class EncryptedLoadTests
{
    private const string Password = "Test-Password-1";
    private const string MainType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";

    private static readonly EncryptionSettings s_agile = new() { SpinCount = 10_000 };
    private static readonly EncryptionSettings s_standard = new() { Kind = EncryptionKind.Standard };

    [TestMethod]
    [DataRow(EncryptionKind.Agile, true)]
    [DataRow(EncryptionKind.Agile, false)]
    [DataRow(EncryptionKind.Standard, true)]
    [DataRow(EncryptionKind.Standard, false)]
    public async Task Load_EncryptedPackage_IsReadAsThePackageItHolds(EncryptionKind kind, bool isSync)
    {
        byte[] plain = Deck();
        byte[] encrypted = Encrypt(plain, kind == EncryptionKind.Agile ? s_agile : s_standard);
        var sink = new CollectingDiagnosticsSink();
        LoadOptions options = Options(Password, sink);

        using Presentation presentation = isSync
            ? Presentation.Load(new MemoryStream(encrypted), options)
            : await Presentation.LoadAsync(TestStreams.NonSeekable(new MemoryStream(encrypted)), options);

        using var expected = Presentation.Load(new MemoryStream(plain));
        Assert.AreEqual(DocumentFormat.Pptx, presentation.SourceFormat);
        Assert.HasCount(2, presentation.Slides);
        CollectionAssert.AreEqual(Names(expected), Names(presentation));
        Assert.IsTrue(presentation.Security.HasPassword);
        Assert.AreEqual(kind, presentation.Security.Encryption?.Kind);
        Assert.AreEqual(kind == EncryptionKind.Agile ? 10_000 : 50_000, presentation.Security.Encryption?.SpinCount);

        // The plain package is one of the blobs of the presentation.
        Assert.IsTrue(presentation.Blobs.GetIds().Any(id => ReadAll(presentation.Blobs.Get(id).OpenRead()).AsSpan().SequenceEqual(plain)));

        string[] expectedCodes = kind == EncryptionKind.Agile ? [] : ["PS3201"];
        CollectionAssert.AreEqual(expectedCodes, sink.Diagnostics.Select(static d => d.Code.Value).Where(static c => c.StartsWith("PS32", StringComparison.Ordinal) || c == "PS2118").ToArray());
    }

    [TestMethod]
    [DataRow(SourceAccess.KeepOpen)]
    [DataRow(SourceAccess.CopyToTemp)]
    [DataRow(SourceAccess.LoadIntoMemory)]
    public void Load_EncryptedFile_DoesNotKeepTheFile(SourceAccess access)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pptx");
        byte[] plain = Deck();
        File.WriteAllBytes(path, Encrypt(plain, s_agile));
        try
        {
            using var presentation = Presentation.Load(path, Options(Password) with { SourceAccess = access });
            File.Delete(path);

            Assert.IsFalse(File.Exists(path));
            presentation.Security.RemovePassword();
            using var expected = Presentation.Load(new MemoryStream(plain));
            Dictionary<string, byte[]> parts = Parts(Save(presentation));
            Dictionary<string, byte[]> expectedParts = Parts(Save(expected));

            // The security settings belong to the presentation part, so removing the password writes that part and its relationships again.
            CollectionAssert.AreEquivalent(expectedParts.Keys, parts.Keys);
            foreach (string name in expectedParts.Keys.Where(static name => !name.Contains("presentation.xml", StringComparison.Ordinal)))
            {
                CollectionAssert.AreEqual(expectedParts[name], parts[name], name);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-008")]
    public void Save_DecryptedDeckWithItsPassword_IsNeverPlain()
    {
        using var presentation = Presentation.Load(new MemoryStream(Encrypt(Deck(), s_agile)), Options(Password));
        using var output = new MemoryStream();

        try
        {
            presentation.Save(output, DocumentFormat.Pptx);
        }
        catch (FeatureNotSupportedException)
        {
            // Until T21.14.02 encrypts the output, the save is refused.
            Assert.AreEqual(0, output.Length);
            return;
        }

        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, output.ToArray()[..4]);
    }

    [TestMethod]
    [DataRow("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", DocumentFormat.Pptm)]
    [DataRow("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml", DocumentFormat.Potx)]
    public void Load_VariantInsideTheContainer_IsTheSourceFormat(string mainType, DocumentFormat expected)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] encrypted = Encrypt(WithMainType(Deck(), mainType), s_agile);

        using var presentation = Presentation.Load(new MemoryStream(encrypted), Options(Password, sink));

        Assert.AreEqual(expected, presentation.SourceFormat);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS2118"), "The container does not state a variant that the content could contradict.");

        // A format that the caller named is contradicted.
        using var named = Presentation.Load(new MemoryStream(encrypted), Options(Password, sink) with { Format = DocumentFormat.Pptx });
        Assert.AreEqual(expected, named.SourceFormat);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS2118"));
    }

    [TestMethod]
    public void Load_OtherDocumentInsideTheContainer_IsUnsupported()
    {
        byte[] encrypted = Encrypt(WithMainType(Deck(), "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"), s_agile);

        Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(new MemoryStream(encrypted), Options(Password)));
    }

    [TestMethod]
    [Requirement("FR-SEC-003")]
    [Requirement("FR-SEC-004")]
    public void Load_WithoutTheRightPassword_Fails()
    {
        byte[] encrypted = Encrypt(Deck(), s_agile);

        Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(encrypted)));
        Assert.ThrowsExactly<InvalidPasswordException>(() => Presentation.Load(new MemoryStream(encrypted), Options("test-password-1")));
    }

    [TestMethod]
    [Requirement("FR-SEC-003")]
    public void Load_ProviderGivesThePasswordAtTheSecondAttempt_Loads()
    {
        var requests = new List<PasswordRequest>();
        var options = new LoadOptions
        {
            PasswordProvider = request =>
            {
                requests.Add(request);
                return SecretValue.FromChars(request.Attempt == 1 ? "wrong" : Password);
            },
        };

        using var presentation = Presentation.Load(new MemoryStream(Encrypt(Deck(), s_agile)), options);

        Assert.HasCount(2, presentation.Slides);
        Assert.AreEqual("1 2", string.Join(' ', requests.Select(static r => r.Attempt)));
        Assert.AreEqual(DocumentFormat.Pptx, requests[0].Format);
    }

    [TestMethod]
    [Requirement("FR-SEC-027")]
    public void Load_ChangedCiphertext_FailsTheIntegrityCheck()
    {
        byte[] encrypted = Encrypt(Deck(), s_agile, static package => package[package.Length / 2] ^= 1);

        CorruptDocumentException failure = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(encrypted), Options(Password)));

        Assert.AreEqual("PS3202", failure.Code.Value);
    }

    [TestMethod]
    public void Load_FilesOfPowerPoint_ReadsBothSlides()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
        foreach (JsonElement file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            byte[] bytes = EncryptionCorpus.Read(EncryptionCorpus.AgileQuery, file.GetProperty("corpusId").GetString()!, file.GetProperty("sha256").GetString()!);

            using var presentation = Presentation.Load(new MemoryStream(bytes), Options(file.GetProperty("password").GetString()!));

            Assert.HasCount(2, presentation.Slides);
            Assert.AreEqual(100_000, presentation.Security.Encryption?.SpinCount);
            Assert.IsTrue(presentation.Security.Encryption?.HasIntegrity);
        }
    }

    private static string ManifestPath()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return Path.Combine(directory ?? throw new AssertFailedException("The repository root was not found."), "corpus", "security", "ooxml-agile", "manifest.json");
    }

    private static byte[] Deck()
    {
        return new RepairDeck().Build().Build();
    }

    private static string[] Names(Presentation presentation)
    {
        return [.. presentation.Slides.Select(static slide => slide.Layout?.Name + "/" + slide.Shapes.Shapes.Count)];
    }

    private static LoadOptions Options(string password, IDiagnosticsSink? sink = null)
    {
        LoadOptions options = new() { Password = SecretValue.FromChars(password) };
        return sink is null ? options : options with { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Dictionary<string, byte[]> Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        return zip.Entries.ToDictionary(static entry => entry.FullName, static entry => ReadAll(entry.Open()), StringComparer.Ordinal);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using (stream)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private static byte[] WithMainType(byte[] package, string mainType)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("[Content_Types].xml")!;
            string xml = Encoding.UTF8.GetString(ReadAll(entry.Open()));
            StringAssert.Contains(xml, MainType, StringComparison.Ordinal);
            entry.Delete();
            using Stream content = zip.CreateEntry("[Content_Types].xml").Open();
            content.Write(Encoding.UTF8.GetBytes(xml.Replace(MainType, mainType, StringComparison.Ordinal)));
        }

        return stream.ToArray();
    }

    private static byte[] Encrypt(byte[] package, EncryptionSettings settings, Action<byte[]>? damage = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var blobs = new BlobStore();
        using var output = new MemoryStream();
        IBlobSource source = blobs.Get(blobs.Add(package));
        if (settings.Kind == EncryptionKind.Standard)
        {
            EncryptedContainerWriter.WriteStandard(source, Password, output, scope, RandomSource.CreateDeterministic(7));
        }
        else
        {
            EncryptedContainerWriter.WriteAgile(source, AgileEncryptionParameters.FromSettings(settings), Password, output, scope, RandomSource.CreateDeterministic(7));
        }

        if (damage is null)
        {
            return output.ToArray();
        }

        output.Position = 0;
        using var file = CompoundFile.Open(output, scope);
        byte[] info = ReadAll(file.Root.GetStream("EncryptionInfo")!.OpenRead());
        byte[] content = ReadAll(file.Root.GetStream("EncryptedPackage")!.OpenRead());
        damage(content);
        using var changed = CompoundFile.Create(CfbVersion.V3);
        changed.Root.AddStream("EncryptionInfo").SetContent(info);
        changed.Root.AddStream("EncryptedPackage").SetContent(content);
        using var result = new MemoryStream();
        changed.Save(result, new CfbWriteOptions(), scope);
        return result.ToArray();
    }
}
