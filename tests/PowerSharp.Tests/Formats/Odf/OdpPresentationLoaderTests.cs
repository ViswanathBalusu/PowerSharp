// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Objects;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdpPresentationLoader"/> through the public entry points (IR-ODP-002, FR-ODP-393, FR-ODP-453): packages, templates, flat and encrypted
/// files that are written by hand are found by detection and read into the model, with what has no place in it kept and reported.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ODP-002")]
public sealed class OdpPresentationLoaderTests
{
    private const string Text = "text/xml";
    private const string Title = "<draw:frame svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\"><draw:text-box><text:p>Hello</text:p></draw:text-box></draw:frame>";

    /// <summary>The bytes of a package with one slide.</summary>
    internal static byte[] Package(string shapes = Title, string automatic = "", string styles = "", string scripts = "<office:scripts/>", params (string Name, byte[] Content, string MediaType)[] files)
    {
        return OdfPackageRun.Write([("content.xml", Content(shapes, automatic, scripts), Text), ("styles.xml", Styles(styles), Text), ("meta.xml", Meta(), Text), .. files]);
    }

    private static byte[] Content(string shapes, string automatic, string scripts)
    {
        return Encoding.UTF8.GetBytes(
            "<office:document-content " + OdfReadRun.Namespaces + " office:version=\"1.3\">" + scripts + "<office:automatic-styles>" + automatic + "</office:automatic-styles><office:body><office:presentation>"
            + "<draw:page draw:name=\"First\" draw:master-page-name=\"Default\">" + shapes + "</draw:page></office:presentation></office:body></office:document-content>");
    }

    private static byte[] Styles(string styles)
    {
        return Encoding.UTF8.GetBytes(
            "<office:document-styles " + OdfReadRun.Namespaces + " office:version=\"1.3\"><office:styles>" + styles + "</office:styles><office:automatic-styles>" + OdfReadRun.PageLayout
            + "</office:automatic-styles><office:master-styles>" + OdfReadRun.Master + "</office:master-styles></office:document-styles>");
    }

    private static byte[] Meta()
    {
        return Encoding.UTF8.GetBytes(
            "<office:document-meta " + OdfReadRun.Namespaces + " office:version=\"1.3\"><office:meta><meta:generator>LibreOffice/24.8.1.2$Linux_X86_64</meta:generator><dc:title>Deck</dc:title></office:meta></office:document-meta>");
    }

    private static string TextOf(Presentation presentation)
    {
        return ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.GetPlainText();
    }

    private static LoadOptions Collect(CollectingDiagnosticsSink sink)
    {
        return new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    [TestMethod]
    public void Load_Package_ReadsEveryPart()
    {
        using var stream = new MemoryStream(Package());
        using var presentation = Presentation.Load(stream);

        Assert.AreEqual(DocumentFormat.Odp, presentation.SourceFormat);
        Assert.HasCount(1, presentation.Slides);
        Assert.AreEqual("First", presentation.Slides[0].Name);
        Assert.AreEqual("Hello", TextOf(presentation));
        Assert.AreEqual("Deck", presentation.Properties.Core.Title);
        Assert.AreEqual(OdfReadRun.Cm(28), (long)presentation.SlideSize.Width.Emu);
        Assert.HasCount(1, presentation.Masters);
        Assert.AreEqual((1, 3), (presentation.OdfSource!.Version.Major, presentation.OdfSource.Version.Minor));
        Assert.AreEqual(OdfProducer.LibreOffice, presentation.OdfSource.Generator.Producer);
        Assert.AreEqual(presentation.Version, presentation.LoadedVersion);
    }

    [TestMethod]
    public async Task LoadAsync_Package_GivesTheSameSlides()
    {
        using var stream = new MemoryStream(Package());
        using Presentation presentation = await Presentation.LoadAsync(stream);

        Assert.AreEqual("Hello", TextOf(presentation));
    }

    [TestMethod]
    public void Load_Template_IsNamedByThePackage()
    {
        using var run = new ScopeRun();
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: true, run.Scope);
        Copy(Package(), writer);
        using var stream = new MemoryStream(ScopeRun.Save(writer));

        using var presentation = Presentation.Load(stream);

        Assert.AreEqual(DocumentFormat.Otp, presentation.SourceFormat);
        Assert.AreEqual("Hello", TextOf(presentation));
    }

    [TestMethod]
    public void Load_FlatFile_ReadsTheSections()
    {
        string document = "<?xml version=\"1.0\"?><office:document " + OdfReadRun.Namespaces + " office:version=\"1.4\" office:mimetype=\"" + OdfPackageRun.PresentationType + "\">"
            + "<office:meta><dc:title>Flat</dc:title></office:meta><office:automatic-styles>" + OdfReadRun.PageLayout + "</office:automatic-styles><office:master-styles>" + OdfReadRun.Master
            + "</office:master-styles><office:body><office:presentation><draw:page draw:name=\"First\" draw:master-page-name=\"Default\">" + Title
            + "</draw:page></office:presentation></office:body></office:document>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(document));

        using var presentation = Presentation.Load(stream);

        Assert.AreEqual(DocumentFormat.Fodp, presentation.SourceFormat);
        Assert.AreEqual("Flat", presentation.Properties.Core.Title);
        Assert.AreEqual("Hello", TextOf(presentation));
        Assert.AreEqual(4, presentation.OdfSource!.Version.Minor);
    }

    [TestMethod]
    [Requirement("FR-ODP-343")]
    public void Load_EncryptedEntries_AreReadWithThePasswordAndKeepIt()
    {
        byte[] package = Encrypt(Package(), "secret");

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(package)));
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => Presentation.Load(new MemoryStream(package), new LoadOptions { Password = SecretValue.FromChars("other") }));
        using var presentation = Presentation.Load(new MemoryStream(package), new LoadOptions { Password = SecretValue.FromChars("secret") });

        Assert.AreEqual("Hello", TextOf(presentation));
        Assert.AreEqual("Deck", presentation.Properties.Core.Title);
        Assert.IsTrue(presentation.Security.Password!.AsSpan().SequenceEqual("secret"));
    }

    [TestMethod]
    [Requirement("FR-ODP-393")]
    public void Load_FilesAndScriptsWithoutAPlace_AreKeptAndReportedWhenDropped()
    {
        byte[] script = "<x/>"u8.ToArray();
        byte[] package = Package(
            scripts: "<office:scripts><script:event-listener script:event-name=\"dom:load\"/></office:scripts>",
            files: [("Basic/Standard/script-lb.xml", script, Text), ("custom/data.bin", [1, 2, 3], "application/octet-stream")]);
        using var presentation = Presentation.Load(new MemoryStream(package));

        string[] paths = [.. presentation.OdfSource!.Files.Select(static file => file.Path)];
        CollectionAssert.AreEquivalent((string[])["Basic/Standard/script-lb.xml", "custom/data.bin"], paths);
        Assert.IsTrue(presentation.Settings.Preserved.Any(static payload => payload.LocalName == "scripts"));

        var sink = new CollectingDiagnosticsSink();
        presentation.Save(new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        string[] dropped = [.. sink.Diagnostics.Where(static d => d.Code.Value == "PS0102").Select(static d => d.Message)];
        Assert.IsTrue(dropped.Any(static text => text.Contains("application/octet-stream", StringComparison.Ordinal)));
        Assert.IsTrue(dropped.Any(static text => text.Contains("scripts", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-DOM-303")]
    public void Load_DropEmbeddedBinaries_LeavesOutScriptsAndObjects()
    {
        byte[] script = "<x/>"u8.ToArray();
        byte[] package = Package(
            shapes: OdfPackageRun.Frame("<draw:object-ole xlink:href=\"./Object 1\"/>"),
            scripts: "<office:scripts><script:event-listener script:event-name=\"dom:load\"/></office:scripts>",
            files: [("Basic/Standard/script-lb.xml", script, Text), ("Object 1", [1, 2, 3], "application/octet-stream")]);
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Load(new MemoryStream(package), Collect(sink) with { DropEmbeddedBinaries = true });

        Assert.IsEmpty(presentation.OdfSource!.Files.Where(static file => file.Path.StartsWith("Basic/", StringComparison.Ordinal)));
        Assert.IsFalse(presentation.Settings.Preserved.Any(static payload => payload.LocalName == "scripts"));
        Assert.IsFalse(presentation.Slides[0].Shapes.Shapes.Any(static shape => shape is OleObjectFrame));
    }

    [TestMethod]
    [Requirement("FR-ODP-453")]
    public void Load_DamagedParts_FailWithTheFormatAndNothingElse()
    {
        byte[] malformed = OdfPackageRun.Write(("content.xml", "<office:document-content"u8.ToArray(), Text));
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(malformed)));
        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));

        byte[] empty = OdfPackageRun.Write(("content.xml", Encoding.UTF8.GetBytes("<office:document-content " + OdfReadRun.Namespaces + "><office:body/></office:document-content>"), Text));
        exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(empty)));
        Assert.Contains("office:presentation", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    public void Load_ExternalEntity_IsNotExpanded()
    {
        byte[] content = Content("<draw:frame><draw:text-box><text:p>a&x;b</text:p></draw:text-box></draw:frame>", string.Empty, string.Empty);
        byte[] declared = [.. "<!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/hosts\">]>"u8, .. content];

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => Presentation.Load(new MemoryStream(OdfPackageRun.Write(("content.xml", declared, Text)))));
    }

    [TestMethod]
    public void Load_TwiceWithoutASeed_GivesTheSameIdentifiers()
    {
        byte[] package = Package();
        using var first = Presentation.Load(new MemoryStream(package));
        using var second = Presentation.Load(new MemoryStream(package));

        Assert.AreEqual(first.Slides[0].Shapes.Shapes[0].Id, second.Slides[0].Shapes.Shapes[0].Id);
    }

    [TestMethod]
    [Requirement("IR-ODP-001")]
    public void LoadOptions_Odp_IsValidatedAndUsed()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new LoadOptions { Odp = null! }.Validate());
        _ = Assert.ThrowsExactly<ArgumentException>(() => new LoadOptions { Odp = new OdpLoadOptions { UnitlessGradientAngles = (UnitlessAngleMode)9 } }.Validate());

        byte[] package = Package("<draw:measure svg:x1=\"1cm\" svg:y1=\"1cm\" svg:x2=\"5cm\" svg:y2=\"1cm\"/>");
        using var reported = Presentation.Load(new MemoryStream(package));
        using var silent = Presentation.Load(new MemoryStream(package), new LoadOptions { Odp = new OdpLoadOptions { ReportConversion = false } });

        Assert.IsNotEmpty(reported.LoadReport.Conversion!.Losses);
        Assert.IsEmpty(silent.LoadReport.Conversion!.Losses);
    }

    private static void Copy(byte[] package, OdfPackageWriter writer)
    {
        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(package));
        foreach ((OdfRootKind kind, string name) in ((OdfRootKind, string)[])[(OdfRootKind.Content, "content.xml"), (OdfRootKind.Styles, "styles.xml"), (OdfRootKind.Meta, "meta.xml")])
        {
            using Stream entry = archive.GetEntry(name)!.Open();
            var part = System.Xml.Linq.XDocument.Load(entry);
            writer.SetPart(kind, xml =>
            {
                foreach (System.Xml.Linq.XElement child in part.Root!.Elements())
                {
                    child.WriteTo(xml);
                }
            });
        }

        SetSettings(writer);
    }

    private static void SetSettings(OdfPackageWriter writer)
    {
        writer.SetPart(OdfRootKind.Settings, static xml => xml.WriteElementString("office", "settings", OdfNamespaces.OfficeUri, string.Empty));
    }

    private static byte[] Encrypt(byte[] package, string password)
    {
        using var run = new ScopeRun();
        using var secret = SecretValue.FromChars(password);
        using var encryptor = new OdfEntryEncryptor(secret, new OdfEncryptionOptions { Pbkdf2Iterations = OdfEncryptionOptions.MinPbkdf2Iterations }, run.Blobs, run.Scope);
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope);
        writer.SetEncryption(encryptor);
        Copy(package, writer);
        return ScopeRun.Save(writer);
    }

    private sealed class ScopeRun : IDisposable
    {
        public OperationScope Scope { get; } = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        public BlobStore Blobs { get; } = new();

        public static byte[] Save(OdfPackageWriter writer)
        {
            using var output = new MemoryStream();
            writer.Write(output);
            return output.ToArray();
        }

        public void Dispose()
        {
            Blobs.Dispose();
            Scope.Dispose();
        }
    }
}
