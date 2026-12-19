// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Interop;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests against the encrypted PPTX files that PowerPoint wrote (T32.01.09, FR-SEC-050, FR-SEC-055, SR-SEC-002): the files of
/// <c>corpus/security/ooxml-agile</c> open with their recorded passwords, fail with another password, verify their integrity and decrypt to a package that
/// is the deck they were made from, and what PowerSharp writes agrees with what PowerPoint wrote. The comparison covers the four streams of
/// <c>\006DataSpaces</c> byte for byte, the entries of the container, the layout of the <c>EncryptionInfo</c> XML (every attribute, in order, with the lengths
/// of the binary values, because the values themselves are random) and the framing of <c>EncryptedPackage</c>.
/// </summary>
/// <remarks>
/// <para>
/// The files were saved by PowerPoint 16.0 build 20625 (Office Home &amp; Business 2019 retail), which the manifest records with the made-up test
/// passwords. That build writes agile SHA-512/AES-256 only: its <c>SetPasswordEncryptionOptions</c> refuses AES and has no effect on a PPTX. So no
/// SHA-1/AES-128 file and no standard (2007) file is in the corpus; the manifest lists them under <c>notProduced</c> with the reason, and
/// <see cref="Manifest_StatesWhatCouldNotBeProduced"/> keeps that statement honest. The interop job (<c>AgileEncryptionInteropTests</c>) opens PowerSharp's
/// SHA-1/AES-128 output in PowerPoint instead.
/// </para>
/// <para>
/// The expected values here are the facts of the fixture files (their stored parameters and the structure of [MS-OFFCRYPTO]), not output of the code under
/// test. The privacy checks are the ones of the manifest: no creator, last-modified-by, company or manager, and no <c>C:\Users</c> path, in any part.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-050")]
[Requirement("FR-SEC-055")]
[Requirement("SR-SEC-002")]
public sealed partial class AgileFixtureTests
{
    private const string FixtureFolder = "ooxml-agile";

    private static readonly string[] s_expectedParts =
        ["[Content_Types].xml", "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/slides/slide2.xml", "docProps/core.xml", "docProps/app.xml"];

    private static readonly string[] s_rootEntries = ["\u0006DataSpaces", "EncryptionInfo", "EncryptedPackage"];

    private static readonly string[] s_valueAttributes =
        ["saltValue", "encryptedHmacKey", "encryptedHmacValue", "encryptedVerifierHashInput", "encryptedVerifierHashValue", "encryptedKeyValue"];

    public sealed record Fixture(
        string File,
        string CorpusId,
        string Sha256,
        long Size,
        string Password,
        string Cipher,
        int KeyBits,
        string Chaining,
        string Hash,
        int SpinCount)
    {
        public string Path => EncryptionCorpus.Require(EncryptionCorpus.AgileQuery, CorpusId, Sha256).CachePath;

        public byte[] Bytes => EncryptionCorpus.Read(EncryptionCorpus.AgileQuery, CorpusId, Sha256);

        public override string ToString()
        {
            return File;
        }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    public static IEnumerable<object[]> Fixtures => Load().Select(static f => new object[] { f });

    // ------------------------------------------------------------------ helpers

    private static string RepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new AssertFailedException("The repository root (the folder with PowerSharp.slnx) was not found above " + AppContext.BaseDirectory);
    }

    private static string ManifestPath()
    {
        return Path.Combine(RepositoryRoot(), "corpus", "security", FixtureFolder, "manifest.json");
    }

    private static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
    }

    private static List<Fixture> Load()
    {
        using JsonDocument manifest = ReadManifest();
        var fixtures = new List<Fixture>();
        foreach (JsonElement file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            JsonElement encryption = file.GetProperty("encryption");
            fixtures.Add(new Fixture(
                file.GetProperty("file").GetString()!,
                file.GetProperty("corpusId").GetString()!,
                file.GetProperty("sha256").GetString()!,
                file.GetProperty("size").GetInt64(),
                file.GetProperty("password").GetString()!,
                encryption.GetProperty("cipher").GetString()!,
                encryption.GetProperty("keyBits").GetInt32(),
                encryption.GetProperty("chaining").GetString()!,
                encryption.GetProperty("hash").GetString()!,
                encryption.GetProperty("spinCount").GetInt32()));
        }

        return fixtures;
    }

    private static byte[] ReadStream(CfbStorage storage, params string[] path)
    {
        CfbStorage current = storage;
        for (int i = 0; i < path.Length - 1; i++)
        {
            current = current.GetStorage(path[i]) ?? throw new AssertFailedException("The storage " + path[i] + " is missing.");
        }

        CfbStreamEntry entry = current.GetStream(path[^1]) ?? throw new AssertFailedException("The stream " + path[^1] + " is missing.");
        using Stream stream = entry.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The entries of a container as "path (storage|stream)" in ordinal order, for a comparison of the structure.
    private static string[] Structure(CfbStorage storage, string prefix = "")
    {
        var entries = new List<string>();
        foreach (CfbEntry entry in storage.Entries)
        {
            string name = prefix + entry.Name.Replace("\u0006", "\\006", StringComparison.Ordinal);
            if (entry is CfbStorage child)
            {
                entries.Add(name + " (storage, class " + child.ClassId + ")");
                entries.AddRange(Structure(child, name + "/"));
            }
            else
            {
                entries.Add(name + " (stream)");
            }
        }

        entries.Sort(StringComparer.Ordinal);
        return [.. entries];
    }

    private sealed record Opened(CfbStorage Root, AgileEncryptionInfo Agile, byte[] InfoBytes);

    private static Opened Open(CompoundFile file, Run run)
    {
        byte[] info = ReadStream(file.Root, "EncryptionInfo");
        AgileEncryptionInfo agile = EncryptionInfoReader.Read(info, run.Scope).Agile ?? throw new AssertFailedException("The EncryptionInfo is not agile.");
        return new Opened(file.Root, agile, info);
    }

    // The reader side of T32.01.02 to T32.01.05: the verifier, the integrity check and the package reader.
    private static byte[]? Decrypt(Run run, byte[] container, string password)
    {
        using var input = new MemoryStream(container, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        Opened opened = Open(file, run);
        using var verifier = new AgilePasswordVerifier(opened.Agile, run.Scope);
        using var secret = SecretValue.FromChars(password);
        if (!verifier.Verify(secret))
        {
            return null;
        }

        using var integrity = DataIntegrityVerifier.Create(opened.Agile, verifier.PackageKey, run.Scope);
        Assert.IsNotNull(integrity, "The file has dataIntegrity.");
        using Stream package = file.Root.GetStream("EncryptedPackage")!.OpenRead();
        BlobId id = EncryptedPackageReader.DecryptAgile(package, opened.Agile, verifier.PackageKey, run.Blobs, run.Scope, null, integrity);
        using Stream plain = run.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        plain.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] EncryptWithPowerSharp(Run run, byte[] package, string password, AgileEncryptionParameters parameters, ulong seed)
    {
        using var output = new MemoryStream();
        IBlobSource source = run.Blobs.Get(run.Blobs.Add(package));
        EncryptedContainerWriter.WriteAgile(source, parameters, password, output, run.Scope, RandomSource.CreateDeterministic(seed));
        return output.ToArray();
    }

    private static string Latin1(byte[] bytes)
    {
        return Encoding.Latin1.GetString(bytes);
    }

    // ------------------------------------------------------------------ the manifest

    [TestMethod]
    public void Manifest_RecordsEveryFixtureWithItsHashSizePasswordAndProvenance()
    {
        using JsonDocument manifest = ReadManifest();
        JsonElement root = manifest.RootElement;
        Assert.AreEqual("PowerSharp team", root.GetProperty("author").GetString());
        Assert.AreEqual("MIT", root.GetProperty("license").GetString());
        JsonElement producer = root.GetProperty("producer");
        Assert.AreEqual("Microsoft PowerPoint", producer.GetProperty("application").GetString());
        Assert.AreEqual("16.0", producer.GetProperty("version").GetString());
        Assert.AreEqual("20625", producer.GetProperty("build").GetString());
        Assert.Contains("Home & Business 2019", producer.GetProperty("edition").GetString()!);
        Assert.IsFalse(string.IsNullOrWhiteSpace(root.GetProperty("purpose").GetString()));

        string folder = Path.GetDirectoryName(ManifestPath())!;
        Assert.AreEqual(0, Directory.GetFiles(folder).Count(static f => !f.EndsWith("manifest.json", StringComparison.Ordinal)), "Only the manifest is in git (FR-TST-040): the PowerPoint files are in the corpus store.");
        List<Fixture> fixtures = Load();
        Assert.IsGreaterThanOrEqualTo(2, fixtures.Count);
        foreach (Fixture fixture in fixtures)
        {
            Assert.AreEqual("team-authored/" + Path.GetFileNameWithoutExtension(fixture.File), fixture.CorpusId);
            Assert.AreEqual(64, fixture.Sha256.Length, fixture.File);
            Assert.IsFalse(string.IsNullOrEmpty(fixture.Password), fixture.File);
        }
    }

    [TestMethod]
    public void Manifest_AgreesWithTheCorpusEntriesAndTheirContent()
    {
        foreach (Fixture fixture in Load())
        {
            Assert.AreEqual(fixture.Size, EncryptionCorpus.Require(EncryptionCorpus.AgileQuery, fixture.CorpusId, fixture.Sha256).Size, fixture.File);
            byte[] bytes = fixture.Bytes;
            Assert.AreEqual(fixture.Size, bytes.Length, fixture.File);
            Assert.AreEqual(fixture.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), fixture.File);
        }
    }

    [TestMethod]
    public void Manifest_StatesWhatCouldNotBeProduced()
    {
        using JsonDocument manifest = ReadManifest();
        JsonElement notProduced = manifest.RootElement.GetProperty("notProduced");
        string text = notProduced.GetRawText();

        // The corpus has no SHA-1/AES-128 file and no standard-encryption file; the manifest says so and why, and these assertions fail when a fixture is added.
        Assert.Contains("SHA-1", text);
        Assert.Contains("AES-128", text);
        Assert.Contains("standard", text, StringComparison.OrdinalIgnoreCase);
        Assert.IsTrue(Load().All(static f => f.Hash == "SHA512" && f.KeyBits == 256), "Remove the notProduced entry for every parameter set that a fixture covers.");
    }

    [TestMethod]
    public void Fixtures_AreMadeByThePowerSharpTeamAndLicensedForTheCorpus()
    {
        // FR-TST-075: author, tool version and purpose are recorded and the license is MIT or CC0-1.0; the per-file purpose is mandatory.
        using JsonDocument manifest = ReadManifest();
        Assert.IsTrue(manifest.RootElement.GetProperty("license").GetString() is "MIT" or "CC0-1.0");
        foreach (JsonElement file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(file.GetProperty("purpose").GetString()), file.GetProperty("file").GetString());
        }
    }

    // ------------------------------------------------------------------ opening and decrypting

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Fixture_IsDetectedAsAgileAndItsDescriptorIsThatOfThePowerPointFile(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        EncryptedContainerInfo container = EncryptedContainerDetector.Detect(input, run.Scope);
        input.Position = 0;
        using var file = CompoundFile.Open(input, run.Scope);
        Opened opened = Open(file, run);

        Assert.AreEqual(EncryptedContainerScheme.Agile, container.Scheme);
        Assert.AreEqual(new EncryptionVersion(4, 4, 0x40), container.Version);
        Assert.AreEqual(fixture.Cipher, AgileEncryptor.NameOf(opened.Agile.KeyData.Cipher));
        Assert.AreEqual(fixture.KeyBits, opened.Agile.KeyData.KeyBits);
        Assert.AreEqual(fixture.Chaining, AgileEncryptor.NameOf(opened.Agile.KeyData.Chaining));
        Assert.AreEqual(fixture.Hash, AgileEncryptor.NameOf(opened.Agile.KeyData.Hash).Replace("-", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual((uint)fixture.SpinCount, opened.Agile.PasswordKeyEncryptor!.SpinCount);
        Assert.AreEqual(16, opened.Agile.KeyData.BlockSize);
        Assert.AreEqual(16, opened.Agile.KeyData.SaltSize);
        Assert.IsNotNull(opened.Agile.DataIntegrity, "PowerPoint writes dataIntegrity.");
        Assert.AreEqual(0, opened.Agile.CertificateKeyEncryptorCount);
        Assert.AreEqual(0, opened.Agile.IgnoredKeyEncryptorCount);
        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Fixture_OpensWithItsPasswordAndNotWithAnother(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        Opened opened = Open(file, run);
        using var verifier = new AgilePasswordVerifier(opened.Agile, run.Scope);

        using var right = SecretValue.FromChars(fixture.Password);
        using var wrong = SecretValue.FromChars(fixture.Password + "x");
        using var lowerCase = SecretValue.FromChars(fixture.Password.ToLowerInvariant());

        Assert.IsFalse(verifier.Verify(wrong));
        Assert.IsTrue(!fixture.Password.Any(char.IsUpper) || !verifier.Verify(lowerCase), "The password is case sensitive.");
        Assert.IsTrue(verifier.Verify(right));
        input.Position = 0;
        Assert.IsTrue(SecurityInspector.CheckPassword(input, run.Scope, fixture.File, fixture.Password));
        input.Position = 0;
        Assert.IsFalse(SecurityInspector.CheckPassword(input, run.Scope, fixture.File, fixture.Password + "x"));
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Fixture_DecryptsToTheDeckItWasMadeFrom(Fixture fixture)
    {
        using var run = new Run();

        byte[]? package = Decrypt(run, fixture.Bytes, fixture.Password);

        Assert.IsNotNull(package);
        Assert.IsNull(Decrypt(run, fixture.Bytes, fixture.Password + "x"));
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        string[] names = [.. zip.Entries.Select(static e => e.FullName)];
        CollectionAssert.IsSubsetOf(
            s_expectedParts,
            names);
        Assert.IsTrue(names.Any(static n => n.StartsWith("ppt/notesSlides/", StringComparison.Ordinal)), "The notes of the second slide.");
        Assert.IsTrue(names.Any(static n => n.StartsWith("ppt/media/", StringComparison.Ordinal)), "The picture of the first slide.");
        Assert.Contains("PowerSharp encryption fixture", ReadEntry(zip, "ppt/slides/slide1.xml"));
        Assert.Contains("Rectangle with text", ReadEntry(zip, "ppt/slides/slide1.xml"));
        Assert.Contains("Second slide", ReadEntry(zip, "ppt/slides/slide2.xml"));
        Assert.Contains("PowerSharp encryption fixture", ReadEntry(zip, "docProps/core.xml"), "The title property.");
        string picture = names.First(static n => n.StartsWith("ppt/media/", StringComparison.Ordinal));
        Assert.AreEqual("89504e470d0a1a0a", Convert.ToHexStringLower(ReadBytes(zip, picture)[..8]), "The picture is a PNG.");

        // The EncryptedPackage stream states the size of the package it holds (FR-SEC-055: the stream is as long as the plaintext plus the padding of its last block).
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] encrypted = ReadStream(file.Root, "EncryptedPackage");
        Assert.AreEqual((ulong)package.Length, BitConverter.ToUInt64(encrypted, 0));
        Assert.AreEqual(8 + ((package.Length + 15) / 16 * 16), encrypted.Length);
        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Fixture_HoldsNoPersonalInformation(Fixture fixture)
    {
        using var run = new Run();
        byte[] package = Decrypt(run, fixture.Bytes, fixture.Password)!;
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);

        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            string text = Latin1(ReadBytes(zip, entry.FullName));
            Assert.DoesNotContain("C:\\Users", text, StringComparison.OrdinalIgnoreCase, entry.FullName);
            Assert.DoesNotContain("C:/Users", text, StringComparison.OrdinalIgnoreCase, entry.FullName);
        }

        string core = ReadEntry(zip, "docProps/core.xml");
        foreach (string element in new[] { "dc:creator", "cp:lastModifiedBy" })
        {
            Match match = Regex.Match(core, "<" + element + ">([^<]*)</" + element + ">|<" + element + "\\s*/>");
            string value = match.Success ? match.Groups[1].Value : string.Empty;
            Assert.IsTrue(value is "" or "PowerSharp team", element + " is '" + value + "'");
        }

        string app = ReadEntry(zip, "docProps/app.xml");
        foreach (string element in new[] { "Company", "Manager" })
        {
            Match match = Regex.Match(app, "<" + element + ">([^<]*)</" + element + ">");
            Assert.IsTrue(!match.Success || match.Groups[1].Value.Length == 0, element + " is empty or absent.");
        }

        // The container itself holds no property set or name: only the three root entries of an encrypted package.
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        CollectionAssert.AreEquivalent(s_rootEntries, file.Root.Entries.Select(static e => e.Name).ToArray());
    }

    /// <summary>Decrypts a fixture of the corpus folder with its recorded password, for the interop tests that start from PowerPoint's own package.</summary>
    /// <param name="file">The file name in the manifest.</param>
    /// <returns>The path of the fixture, its password and the decrypted package.</returns>
    internal static (string Path, string Password, byte[] Package) DecryptFixture(string file)
    {
        Fixture fixture = Load().Single(f => f.File == file);
        using var run = new Run();
        return (fixture.Path, fixture.Password, Decrypt(run, fixture.Bytes, fixture.Password)!);
    }

    /// <summary>Gets the fixtures of the manifest: path and password of each.</summary>
    /// <returns>The fixtures, in the order of the manifest.</returns>
    internal static IReadOnlyList<(string Path, string Password)> FixtureFiles()
    {
        return [.. Load().Select(static f => (f.Path, f.Password))];
    }
    private static byte[] ReadBytes(ZipArchive zip, string name)
    {
        using Stream stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string ReadEntry(ZipArchive zip, string name)
    {
        return Encoding.UTF8.GetString(ReadBytes(zip, name));
    }

    // ------------------------------------------------------------------ what PowerSharp writes against what PowerPoint wrote (the "byte for byte" comparison of T32.01.09)

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void DataSpaces_PowerSharpWritesTheStreamsOfPowerPointByteForByte(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        CfbStorage dataSpaces = file.Root.GetStorage("\u0006DataSpaces")!;

        // PowerPoint's streams are the reference: 76, 112, 64 and 200 bytes.
        byte[] version = ReadStream(dataSpaces, "Version");
        byte[] map = ReadStream(dataSpaces, "DataSpaceMap");
        byte[] definition = ReadStream(dataSpaces, "DataSpaceInfo", "StrongEncryptionDataSpace");
        byte[] primary = ReadStream(dataSpaces, "TransformInfo", "StrongEncryptionTransform", "\u0006Primary");
        Assert.AreEqual(76, version.Length);
        Assert.AreEqual(112, map.Length);
        Assert.AreEqual(64, definition.Length);
        Assert.AreEqual(200, primary.Length);

        CollectionAssert.AreEqual(version, DataSpacesWriter.BuildVersion());
        CollectionAssert.AreEqual(map, DataSpacesWriter.BuildDataSpaceMap());
        CollectionAssert.AreEqual(definition, DataSpacesWriter.BuildStrongEncryptionDataSpace());
        CollectionAssert.AreEqual(primary, DataSpacesWriter.BuildPrimary());

        // The same through the container that PowerSharp writes.
        byte[] written = EncryptWithPowerSharp(run, [1, 2, 3], "pw", AgileEncryptionParameters.FromSettings(new EncryptionSettings { SpinCount = 10000 }), 1);
        using var writtenInput = new MemoryStream(written, writable: false);
        using var writtenFile = CompoundFile.Open(writtenInput, run.Scope);
        CfbStorage ours = writtenFile.Root.GetStorage("\u0006DataSpaces")!;
        CollectionAssert.AreEqual(version, ReadStream(ours, "Version"));
        CollectionAssert.AreEqual(map, ReadStream(ours, "DataSpaceMap"));
        CollectionAssert.AreEqual(definition, ReadStream(ours, "DataSpaceInfo", "StrongEncryptionDataSpace"));
        CollectionAssert.AreEqual(primary, ReadStream(ours, "TransformInfo", "StrongEncryptionTransform", "\u0006Primary"));
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void Container_PowerSharpWritesTheEntriesOfPowerPoint(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] written = EncryptWithPowerSharp(run, Enumerable.Range(0, 5000).Select(static i => (byte)i).ToArray(), "pw", AgileEncryptionParameters.FromSettings(new EncryptionSettings { SpinCount = 10000 }), 7);
        using var writtenInput = new MemoryStream(written, writable: false);
        using var writtenFile = CompoundFile.Open(writtenInput, run.Scope);

        // Names, kinds and class identifiers (all empty). The times that PowerPoint sets on the storages are not part of the comparison: the writer is deterministic and sets none.
        CollectionAssert.AreEqual(Structure(file.Root), Structure(writtenFile.Root));
        Assert.AreEqual(file.Root.ClassId, writtenFile.Root.ClassId);
        // A difference that is not a defect: PowerPoint writes the container as compound file version 4 (4,096-byte sectors) and PowerSharp as version 3 (512-byte
        // sectors); PowerPoint opens the version 3 output of PowerSharp (AgileEncryptionInteropTests) and PowerSharp reads both.
        Assert.AreEqual(CfbVersion.V4, file.Version, "PowerPoint 2019 writes version 4.");
        Assert.AreEqual(CfbVersion.V3, writtenFile.Version, "PowerSharp writes version 3.");
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void EncryptionInfo_PowerSharpWritesTheXmlLayoutOfPowerPoint(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        byte[] reference = ReadStream(file.Root, "EncryptionInfo");

        // The same parameters as the file (SHA-512, AES-256, CBC, spin count 100,000).
        var parameters = new AgileEncryptionParameters(
            EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, fixture.KeyBits, fixture.SpinCount);
        byte[] written = EncryptWithPowerSharp(run, Enumerable.Range(0, 100).Select(static i => (byte)i).ToArray(), fixture.Password, parameters, 3);
        using var writtenInput = new MemoryStream(written, writable: false);
        using var writtenFile = CompoundFile.Open(writtenInput, run.Scope);
        byte[] ours = ReadStream(writtenFile.Root, "EncryptionInfo");

        // The version and reserved fields, the XML declaration, the element and attribute order, the namespaces and the length of every value.
        CollectionAssert.AreEqual(reference[..8], ours[..8], "04 00 04 00 40 00 00 00");
        Assert.AreEqual(Normalize(reference), Normalize(ours));
        Assert.AreEqual(reference.Length, ours.Length);
        Assert.IsFalse(Latin1(reference).Contains("\n\n", StringComparison.Ordinal));
        foreach (string attribute in s_valueAttributes)
        {
            Assert.AreEqual(
                Regex.Count(Latin1(reference), attribute + "=\"[^\"]*\""),
                Regex.Count(Latin1(ours), attribute + "=\"[^\"]*\""),
                attribute);
        }
    }

    // The XML with each base64 value replaced by its length, so that what is compared is the layout: attribute order, names and sizes.
    private static string Normalize(byte[] info)
    {
        string xml = Encoding.UTF8.GetString(info, 8, info.Length - 8);
        foreach (string attribute in s_valueAttributes)
        {
            xml = Regex.Replace(xml, attribute + "=\"([^\"]*)\"", match => attribute + "=\"<" + match.Groups[1].Value.Length + " chars>\"");
        }

        return xml;
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void PowerSharpEncryption_OfThePackagePowerPointDecrypted_RoundTripsAndFramesLikePowerPoint(Fixture fixture)
    {
        using var run = new Run();
        byte[] package = Decrypt(run, fixture.Bytes, fixture.Password)!;

        byte[] ours = EncryptWithPowerSharp(run, package, fixture.Password, AgileEncryptionParameters.FromSettings(new EncryptionSettings()), 11);

        CollectionAssert.AreEqual(package, Decrypt(run, ours, fixture.Password), "PowerSharp's output decrypts to the same package.");
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        using var ourInput = new MemoryStream(ours, writable: false);
        using var ourFile = CompoundFile.Open(ourInput, run.Scope);
        Assert.AreEqual(ReadStream(file.Root, "EncryptedPackage").Length, ReadStream(ourFile.Root, "EncryptedPackage").Length, "The same plaintext frames to the same length.");
        Assert.AreEqual(ReadStream(file.Root, "EncryptionInfo").Length, ReadStream(ourFile.Root, "EncryptionInfo").Length);
    }

    [TestMethod]
    public void Fixture_WithAFlippedCiphertextBit_FailsTheIntegrityCheck()
    {
        Fixture fixture = Load()[0];
        using var run = new Run();
        byte[] bytes = fixture.Bytes;
        int offset;
        using (var input = new MemoryStream(bytes, writable: false))
        using (var file = CompoundFile.Open(input, run.Scope))
        {
            byte[] encrypted = ReadStream(file.Root, "EncryptedPackage");
            offset = IndexOf(bytes, encrypted.AsSpan(8, 64));
        }

        Assert.IsGreaterThan(0, offset, "The ciphertext of the first blocks is contiguous in the file.");
        bytes[offset + 20] ^= 0x01;

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Decrypt(run, bytes, fixture.Password));
        Assert.Contains("PS3202", run.Codes);
    }

    private static int IndexOf(byte[] haystack, ReadOnlySpan<byte> needle)
    {
        return haystack.AsSpan().IndexOf(needle);
    }
}
