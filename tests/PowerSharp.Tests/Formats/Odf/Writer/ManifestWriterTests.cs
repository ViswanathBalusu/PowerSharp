// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="ManifestWriter"/> (T23.16.01, FR-ODP-011, FR-ODP-370, FR-ODP-394): the exact text of the manifest, the root entry and the
/// version, subdocument directories, sizes and encryption data of encrypted entries, escaping, and what the writer refuses. The expected text is
/// written out by hand from the manifest schema of ODF 1.4 part 2, section 4.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-011")]
public sealed class ManifestWriterTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n";
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";

    private static string Write(OdfVersion version, string mediaType, params ManifestEntry[] entries)
    {
        using var output = new MemoryStream();
        ManifestWriter.Write(output, version, mediaType, entries);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static OdfEncryptionData Encryption(bool keyInfo = false, int? argon2Iterations = null)
    {
        return new OdfEncryptionData(
            "SHA1/1K",
            [0xAA, 0xBB, 0xCC],
            "Blowfish CFB",
            [1, 2, 3, 4, 5, 6, 7, 8],
            null,
            null,
            "PBKDF2",
            16,
            1024,
            [0xFF, 0xFE],
            keyInfo,
            argon2Iterations);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_WithoutEntriesWritesTheRootEntryOnly()
    {
        string text = Write(OdfVersion.Odf13, Presentation);

        Assert.AreEqual(
            Declaration
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + Presentation + "\" />"
            + "</manifest:manifest>",
            text);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_KeepsTheOrderOfTheEntriesAndTheOrderOfTheirAttributes()
    {
        string text = Write(
            OdfVersion.Odf12,
            "application/vnd.oasis.opendocument.presentation-template",
            new ManifestEntry("content.xml", "text/xml"),
            new ManifestEntry("Object 1/", "application/vnd.oasis.opendocument.chart", PreferredViewMode: "read-only"),
            new ManifestEntry("Object 2/", "application/vnd.oasis.opendocument.formula", Version: "1.1"),
            new ManifestEntry("Basic/", ""),
            new ManifestEntry("Pictures/x.png", "image/png"));

        Assert.AreEqual(
            Declaration
            + "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.2\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.2\" manifest:media-type=\"application/vnd.oasis.opendocument.presentation-template\" />"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" />"
            + "<manifest:file-entry manifest:full-path=\"Object 1/\" manifest:version=\"1.2\" manifest:media-type=\"application/vnd.oasis.opendocument.chart\" manifest:preferred-view-mode=\"read-only\" />"
            + "<manifest:file-entry manifest:full-path=\"Object 2/\" manifest:version=\"1.1\" manifest:media-type=\"application/vnd.oasis.opendocument.formula\" />"
            + "<manifest:file-entry manifest:full-path=\"Basic/\" manifest:media-type=\"\" />"
            + "<manifest:file-entry manifest:full-path=\"Pictures/x.png\" manifest:media-type=\"image/png\" />"
            + "</manifest:manifest>",
            text);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_EscapesMarkupAndWritesNonAsciiPathsAsUtf8()
    {
        string text = Write(OdfVersion.Odf14, Presentation, new ManifestEntry("Pictures/a&b \"c\" \u00e4.png", "image/png"));

        StringAssert.Contains(text, "<manifest:file-entry manifest:full-path=\"Pictures/a&amp;b &quot;c&quot; \u00e4.png\" manifest:media-type=\"image/png\" />");
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_AnEncryptedEntryHasItsSizeAndEncryptionDataInTheOrderOfTheSchema()
    {
        string text = Write(OdfVersion.Odf13, Presentation, new ManifestEntry("content.xml", "text/xml", Size: 1234567890123, Encryption: Encryption()));

        StringAssert.Contains(
            text,
            "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"1234567890123\">"
            + "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"qrvM\">"
            + "<manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"AQIDBAUGBwg=\" />"
            + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\" manifest:salt=\"//4=\" />"
            + "</manifest:encryption-data></manifest:file-entry>");
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_TheEncryptionDataOfTheWriterIsReadBackIdenticalByTheManifestReader()
    {
        // Through the package reader of the same library: archive with the manifest, mimetype and content.
        OdfEncryptionData data = Encryption();
        ManifestEntry[] entries = [new ManifestEntry("content.xml", "text/xml", Size: 77, Encryption: data)];
        using var output = new MemoryStream();
        ManifestWriter.Write(output, OdfVersion.Odf13, Presentation, entries);
        byte[] manifest = output.ToArray();
        byte[] archive = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", manifest)
            .Add("content.xml", "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\"/>"u8.ToArray())
            .Build();
        using var source = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var package = OdfPackage.Open(source, scope);

        Assert.IsTrue(package.GetManifest().TryGetEntry("content.xml", out ManifestEntry? read));
        Assert.AreEqual(77L, read.Size);
        Assert.IsNotNull(read.Encryption);
        Assert.AreEqual(data.ChecksumType, read.Encryption.ChecksumType);
        CollectionAssert.AreEqual(data.Checksum.ToArray(), read.Encryption.Checksum.ToArray());
        Assert.AreEqual(data.AlgorithmName, read.Encryption.AlgorithmName);
        CollectionAssert.AreEqual(data.InitialisationVector.ToArray(), read.Encryption.InitialisationVector.ToArray());
        Assert.AreEqual(data.KeyDerivationName, read.Encryption.KeyDerivationName);
        Assert.AreEqual(data.KeySize, read.Encryption.KeySize);
        Assert.AreEqual(data.IterationCount, read.Encryption.IterationCount);
        CollectionAssert.AreEqual(data.Salt.ToArray(), read.Encryption.Salt.ToArray());
        Assert.IsNull(read.Encryption.StartKeyGenerationName);
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_AnEncryptedEntryWithoutASizeIsRefused()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(
            () => Write(OdfVersion.Odf13, Presentation, new ManifestEntry("content.xml", "text/xml", Encryption: Encryption())));

        Assert.AreEqual("entries", exception.ParamName);
        StringAssert.Contains(exception.Message, "content.xml");
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    [Requirement("FR-ODP-347")]
    public void Write_OpenPgpAndIncompleteArgon2idParametersAreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => Write(OdfVersion.Odf14, Presentation, new ManifestEntry("a", "", Size: 1, Encryption: Encryption(keyInfo: true))));
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => Write(OdfVersion.Odf14, Presentation, new ManifestEntry("a", "", Size: 1, Encryption: Encryption(argon2Iterations: 3))));
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_RefusesTheRootARepeatedPathAndAnEmptyPath()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(OdfVersion.Odf13, Presentation, new ManifestEntry("/", Presentation)));
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => Write(OdfVersion.Odf13, Presentation, new ManifestEntry("a.xml", ""), new ManifestEntry("a.xml", "")));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(OdfVersion.Odf13, Presentation, new ManifestEntry("", "")));
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void Write_RefusesNullArgumentsAndAnUndefinedVersion()
    {
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ManifestWriter.Write(null!, OdfVersion.Odf13, Presentation, []));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ManifestWriter.Write(output, OdfVersion.Odf13, null!, []));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ManifestWriter.Write(output, OdfVersion.Odf13, Presentation, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ManifestWriter.Write(output, OdfVersion.Odf13, Presentation, [null!]));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ManifestWriter.Write(output, (OdfVersion)9, Presentation, []));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-394")]
    public void Write_SameInputGivesTheSameBytes()
    {
        ManifestEntry[] entries = [new ManifestEntry("content.xml", "text/xml", Size: 5, Encryption: Encryption()), new ManifestEntry("a/", "")];
        using var first = new MemoryStream();
        using var second = new MemoryStream();

        ManifestWriter.Write(first, OdfVersion.Odf13, Presentation, entries);
        ManifestWriter.Write(second, OdfVersion.Odf13, Presentation, entries);

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
    }
}
