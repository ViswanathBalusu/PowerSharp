// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Fuzz.Odf;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Fuzz.Targets;

// The targets of the OpenDocument reader (T23.26.01, TR-ODP-010, FR-ODP-454). The XML mutator of the engine works on the XML of the manifest and of a flat document, whose seeds
// hold the parts that a hostile file aims at: styles that inherit in a circle, enhanced geometry, SMIL timing, base64 pictures and encryption data. Regression seeds are under
// seeds/<target> next to this file, and tests/PowerSharp.Tests/Formats/Odf/FuzzRegressionTests.cs replays them.

/// <summary>The manifest of a package (<see cref="ManifestReader"/>): the input is <c>META-INF/manifest.xml</c>.</summary>
internal sealed class OdfManifestTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "odf-manifest";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        OdfFuzzDocuments.PlainManifest,
        OdfFuzzDocuments.EncryptedManifest("Blowfish CFB", "manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1024\"", "SHA1/1K"));

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "manifest:full-path=\"", "manifest:media-type=\"", "manifest:version=\"", "manifest:size=\"", "content.xml", "../", "/", "\\", "META-INF/manifest.xml", "Object 1/", "-1", "9223372036854775808",
        "manifest:preferred-view-mode=\"presentation-slide-show\"", "manifest:encryption-data", "mimetype", "%2e%2e/",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(OdfFuzzDocuments.Package(input, isEncrypted: false), writable: false);
        using var zip = ZipPackageReader.Open(stream, scope, ZipRecoveryMode.OnFailure);
        OdfManifest manifest = ManifestReader.Read(zip, scope, "application/vnd.oasis.opendocument.presentation");
        var digest = new StringBuilder();
        foreach (ManifestEntry entry in manifest.Entries)
        {
            _ = digest.Append(entry.FullPath).Append('|').Append(entry.MediaType).Append('|').Append(entry.Size).Append('|').Append(entry.IsEncrypted).Append('\n');
        }

        return new FuzzRunResult(manifest.Entries.Length, manifest.IsReconstructed ? ZipFuzz.Recovered : TextInput.Ok, ZipFuzz.HashOf(digest.ToString()));
    }
}

/// <summary>The encryption data of a package: the input is the manifest of a package whose content part is encrypted, and the load has the password.</summary>
internal sealed class OdfEncryptionTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "odf-encryption";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        OdfFuzzDocuments.EncryptedManifest(
            "http://www.w3.org/2001/04/xmlenc#aes256-cbc",
            "manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"1\"",
            "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k"),
        OdfFuzzDocuments.EncryptedManifest("Blowfish CFB", "manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"1\"", "SHA1/1K"),
        OdfFuzzDocuments.EncryptedManifest(
            "http://www.w3.org/2009/xmlenc11#aes256-gcm",
            "manifest:key-derivation-name=\"urn:org:documentfoundation:names:experimental:office:manifest:argon2id\" manifest:key-size=\"32\" loext:argon2-iterations=\"1\" loext:argon2-memory=\"8\" loext:argon2-lanes=\"1\"",
            "SHA1/1K"));

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "manifest:iteration-count=\"", "manifest:key-size=\"", "manifest:salt=\"", "manifest:initialisation-vector=\"", "manifest:checksum=\"", "AAAA", "====", "PBKDF2", "PGP", "SHA1", "sha1-1k",
        "http://www.w3.org/2001/04/xmlenc#sha256", "http://www.w3.org/2001/04/xmlenc#aes128-cbc", "http://www.w3.org/2001/04/xmlenc#aes192-cbc", "2147483647", "-1", "0", "manifest:keyinfo",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return OdfDocumentTarget.Load(OdfFuzzDocuments.Package(input, isEncrypted: true), DocumentFormat.Odp, scope, OdfFuzzDocuments.Password);
    }
}

/// <summary>A flat document (FODP): the styles, the shapes with enhanced geometry, SMIL animations and pictures in base64 through the whole loader.</summary>
internal sealed class OdfDocumentTarget : IFuzzTarget
{
    private const string Head =
        "<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\""
        + " xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\""
        + " xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:anim=\"urn:oasis:names:tc:opendocument:xmlns:animation:1.0\""
        + " xmlns:smil=\"urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" office:version=\"1.3\" office:mimetype=\"application/vnd.oasis.opendocument.presentation\">";

    private const string Master =
        "<office:automatic-styles><style:page-layout style:name=\"p\"><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"21cm\"/></style:page-layout></office:automatic-styles>"
        + "<office:master-styles><style:master-page style:name=\"M\" style:page-layout-name=\"p\"/></office:master-styles>";

    /// <inheritdoc />
    public string Name => "odf-document";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        Document(
            "<office:styles><style:default-style style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#336699\"/></style:default-style>"
            + "<draw:gradient draw:name=\"g\" draw:style=\"linear\" draw:start-color=\"#ff0000\" draw:end-color=\"#0000ff\" draw:angle=\"450\" draw:border=\"10%\"/>"
            + "<style:style style:name=\"a\" style:family=\"graphic\" style:parent-style-name=\"b\"><style:graphic-properties draw:fill=\"gradient\" draw:fill-gradient-name=\"g\" svg:stroke-width=\"0.1cm\"/></style:style>"
            + "<style:style style:name=\"b\" style:family=\"graphic\"><style:text-properties fo:font-size=\"120%\" fo:color=\"#112233\"/></style:style>"
            + "<text:list-style style:name=\"l\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"-\"/></text:list-style></office:styles>",
            "<draw:rect draw:style-name=\"a\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"5cm\" svg:height=\"2in\"><text:list text:style-name=\"l\"><text:list-item><text:p>One <text:s text:c=\"3\"/>two</text:p></text:list-item></text:list></draw:rect>"),
        Document(
            string.Empty,
            "<draw:custom-shape svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"5cm\" svg:height=\"3cm\" draw:transform=\"rotate (0.5) translate (2cm 3cm)\"><draw:enhanced-geometry svg:viewBox=\"0 0 21600 21600\" draw:type=\"right-arrow\""
            + " draw:modifiers=\"16200 5400\" draw:enhanced-path=\"M 0 ?f0 L ?f1 ?f0 ?f1 0 21600 10800 ?f1 21600 ?f1 ?f2 0 ?f2 Z N\" draw:text-areas=\"0 ?f0 ?f5 ?f2\"><draw:equation draw:name=\"f0\" draw:formula=\"$1 \"/>"
            + "<draw:equation draw:name=\"f1\" draw:formula=\"$0 \"/><draw:equation draw:name=\"f2\" draw:formula=\"21600-$1 \"/><draw:equation draw:name=\"f5\" draw:formula=\"?f1 +?f0\"/>"
            + "<draw:handle draw:handle-position=\"$0 $1\" draw:handle-range-x-minimum=\"0\" draw:handle-range-x-maximum=\"21600\"/></draw:enhanced-geometry></draw:custom-shape>"
            + "<draw:path svg:x=\"1cm\" svg:y=\"9cm\" svg:width=\"4cm\" svg:height=\"2cm\" svg:viewBox=\"0 0 4000 2000\" svg:d=\"M0 0c100 200 300 400 4000 2000z\"/><draw:g><draw:line svg:x1=\"0cm\" svg:y1=\"0cm\" svg:x2=\"3cm\" svg:y2=\"1cm\"/></draw:g>"),
        Document(
            string.Empty,
            "<draw:rect xml:id=\"s1\" draw:id=\"s1\" svg:width=\"5cm\" svg:height=\"2cm\"><text:p>x</text:p></draw:rect><anim:par presentation:node-type=\"timing-root\"><anim:seq presentation:node-type=\"main-sequence\"><anim:par smil:begin=\"next\">"
            + "<anim:par smil:begin=\"0s\"><anim:par smil:begin=\"0s\" smil:fill=\"hold\" presentation:node-type=\"on-click\" presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-fly-in\" presentation:preset-sub-type=\"from-left\">"
            + "<anim:set smil:begin=\"0s\" smil:dur=\"0.001s\" smil:fill=\"hold\" smil:targetElement=\"s1\" smil:attributeName=\"visibility\" smil:to=\"visible\"/>"
            + "<anim:animate smil:dur=\"0.5s\" smil:targetElement=\"s1\" smil:attributeName=\"x\" smil:values=\"0-width/2;x\" smil:keyTimes=\"0;1\"/>"
            + "<anim:animateMotion smil:dur=\"2s\" smil:targetElement=\"s1\" svg:path=\"M0 0 L0.1 0.2 E\"/></anim:par></anim:par></anim:par></anim:seq></anim:par>"),
        Document(
            string.Empty,
            "<draw:frame svg:width=\"2cm\" svg:height=\"2cm\"><draw:image><office:binary-data>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==</office:binary-data></draw:image></draw:frame>"
            + "<draw:frame svg:width=\"9cm\" svg:height=\"2cm\"><table:table><table:table-column table:number-columns-repeated=\"2\"/><table:table-row table:number-rows-repeated=\"2\"><table:table-cell table:number-columns-spanned=\"2\"><text:p>a</text:p></table:table-cell><table:covered-table-cell/></table:table-row></table:table></draw:frame>"));

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "style:parent-style-name=\"", "draw:style-name=\"", "text:c=\"2147483647\"", "table:number-columns-repeated=\"1048576\"", "table:number-rows-repeated=\"", "table:number-columns-spanned=\"", "?f0", "$0", "1e308", "-1cm",
        "0.0001pt", "99999999999cm", "100%", "smil:begin=\"next\"", "smil:dur=\"indefinite\"", "smil:targetElement=\"", "smil:values=\"", "smil:keyTimes=\"", "AAAA", "====", "matrix (1 0 0 1 0 0)", "rotate (", "skewX (",
        "svg:viewBox=\"0 0 0 0\"", "office:binary-data", "draw:g", "draw:page-thumbnail", "text:list", "text:span", "presentation:notes", "#gggggg",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return Load(input.ToArray(), DocumentFormat.Fodp, scope);
    }

    /// <summary>Loads a document.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="format">The format.</param>
    /// <param name="scope">The operation of the run.</param>
    /// <param name="password">The password, or <see langword="null"/>.</param>
    /// <returns>The result of the run.</returns>
    internal static FuzzRunResult Load(byte[] bytes, DocumentFormat format, OperationScope scope, string? password = null)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        LoadOptions options = PptxReaderTarget.OptionsOf(scope);
        if (password is not null)
        {
            options = options with { Password = SecretValue.FromChars(password) };
        }

        using PowerSharp.Presentation presentation = OdpPresentationLoader.Load(stream, format, options, cancellationToken: scope.Cancellation);
        (int elements, string digest) = OdfFuzzDocuments.Describe(presentation);
        return new FuzzRunResult(elements, presentation.LoadReport.Repairs.Count == 0 ? TextInput.Ok : PptxReaderTarget.PartError, ZipFuzz.HashOf(digest));
    }

    private static string Document(string styles, string shapes)
    {
        return Head + styles + Master + "<office:body><office:presentation><draw:page draw:name=\"a\" draw:master-page-name=\"M\">" + shapes + "</draw:page></office:presentation></office:body></office:document>";
    }
}

/// <summary>A package (ODP): the archive, the manifest and the parts through the whole loader.</summary>
internal sealed class OdfPackageTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "odf-package";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [OdfFuzzDocuments.PlainPackage()];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "mimetype", "META-INF/manifest.xml", "META-INF/documentsignatures.xml", "content.xml", "styles.xml", "meta.xml", "settings.xml", "Object 1/content.xml", "Pictures/", "../", "encrypted-package", "Basic/script-lc.xml",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return OdfDocumentTarget.Load(input.ToArray(), DocumentFormat.Odp, scope);
    }
}
