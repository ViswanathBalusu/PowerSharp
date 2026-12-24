// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Scripts;

/// <summary>
/// Tests of <see cref="OdfMacroPreserver"/> (T23.15.03): Basic, dialog and script files, the script element and the macro signatures go from a package to
/// the next one byte for byte, their libraries are named, a signature that would be broken is left out, and another format gets none of it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-362")]
[Requirement("FR-ODP-364")]
public sealed class OdfMacroPreserverTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string Module = "<?xml version=\"1.0\"?><script:module xmlns:script=\"http://openoffice.org/2000/script\" script:name=\"M\">Sub Main&#10;End Sub</script:module>";
    private const string Libraries =
        "<library:libraries xmlns:library=\"http://openoffice.org/2000/library\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">"
        + "<library:library library:name=\"Standard\" library:link=\"false\"/><library:library library:name=\"Tools\" xlink:href=\"file:///x/\" library:link=\"true\"/></library:libraries>";

    private const string Scripts =
        "<office:scripts><office:script script:language=\"ooo:Basic\" xmlns:script=\"urn:oasis:names:tc:opendocument:xmlns:script:1.0\">"
        + "<ooo:libraries xmlns:ooo=\"http://openoffice.org/2004/office\"><ooo:library-embedded ooo:name=\"Inline\"/></ooo:libraries></office:script></office:scripts>";

    private sealed class Run : IDisposable
    {
        public CollectingDiagnosticsSink Sink { get; } = new();

        public BlobStore Blobs { get; } = new();

        public OperationScope Scope { get; private set; } = null!;

        public string[] Codes => [.. Sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];

        public OdfMacros Read(byte[] package, string? content = null)
        {
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            using var opened = OdfPackage.Open(new MemoryStream(package), Scope);
            _ = opened.GetManifest();
            using XmlReader reader = content is null ? opened.CreateXmlReader(opened.Content) : XmlReader.Create(new StringReader(content));
            return OdfMacroPreserver.Read(OdfResourceRegistry.Create(opened, Blobs), Blobs, Scope, reader);
        }

        public byte[] Write(OdfMacros macros, out bool isKept)
        {
            var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, Scope);
            writer.SetPart(OdfRootKind.Content, xml => OdfMacroPreserver.WriteScriptsElement(macros, xml, Blobs, Scope));
            writer.SetPart(OdfRootKind.Styles, static _ => { });
            writer.SetPart(OdfRootKind.Meta, static _ => { });
            writer.SetPart(OdfRootKind.Settings, static _ => { });
            isKept = OdfMacroPreserver.Write(macros, writer, Blobs, Scope);
            using var output = new MemoryStream();
            writer.Write(output);
            return output.ToArray();
        }

        public void Dispose()
        {
            Scope?.Dispose();
            Blobs.Dispose();
        }
    }

    private static string Signature(params string[] uris)
    {
        return "<document-signatures xmlns=\"urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0\"><Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo>"
            + string.Concat(uris.Select(static uri => "<Reference URI=\"" + uri + "\"/>")) + "</SignedInfo></Signature></document-signatures>";
    }

    private static byte[] Package(string content, params (string Path, string Text)[] files)
    {
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.UTF8.GetBytes(Presentation));
        string entries = string.Concat(files.Where(static file => !file.Path.StartsWith("META-INF", StringComparison.Ordinal))
            .Select(static file => "<manifest:file-entry manifest:full-path=\"" + file.Path + "\" manifest:media-type=\"text/xml\"/>"));
        builder.Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(
            "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.4\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>" + entries + "</manifest:manifest>"));
        builder.Add("content.xml", Encoding.UTF8.GetBytes(Content(content)));
        foreach ((string path, string text) in files)
        {
            builder.Add(path, Encoding.UTF8.GetBytes(text));
        }

        return builder.Build();
    }

    private static string Content(string children)
    {
        return "<office:document-content xmlns:office=\"" + OfficeNs + "\" office:version=\"1.4\">" + children + "</office:document-content>";
    }

    private static byte[] Signed(params string[] references)
    {
        return Package(
            Scripts + "<office:body/>",
            ("Basic/script-lc.xml", Libraries),
            ("Basic/Standard/My Module.xml", Module),
            ("Dialogs/Forms/dialog-lb.xml", "<d/>"),
            ("Scripts/python/tools/run.py", "print(1)"),
            ("Pictures/x.bin", "no macro"),
            ("META-INF/macrosignatures.xml", Signature(references)));
    }

    private static string? Text(byte[] package, string path)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        if (zip.GetEntry(path) is not { } entry)
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    public void OdpToOdp_KeepsEveryMacroFileByteForByte()
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Signed("Basic/script-lc.xml", "Basic/Standard/My%20Module.xml", "#ID_1"));

        Assert.IsTrue(macros.IsPresent);
        Assert.HasCount(4, macros.Files);
        byte[] saved = run.Write(macros, out bool isKept);

        Assert.IsTrue(isKept);
        Assert.AreEqual(Libraries, Text(saved, "Basic/script-lc.xml"));
        Assert.AreEqual(Module, Text(saved, "Basic/Standard/My Module.xml"));
        Assert.AreEqual("<d/>", Text(saved, "Dialogs/Forms/dialog-lb.xml"));
        Assert.AreEqual("print(1)", Text(saved, "Scripts/python/tools/run.py"));
        Assert.AreEqual(Signature("Basic/script-lc.xml", "Basic/Standard/My%20Module.xml", "#ID_1"), Text(saved, "META-INF/macrosignatures.xml"));
        Assert.IsNull(Text(saved, "Pictures/x.bin"));
        Assert.DoesNotContain("PS2334", run.Codes);

        using var again = new Run();
        OdfMacros second = again.Read(saved);
        CollectionAssert.AreEqual(macros.Files.OrderBy(static f => f.Path, StringComparer.Ordinal).ToArray(), second.Files.OrderBy(static f => f.Path, StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(macros.Libraries.ToArray(), second.Libraries.ToArray());
        Assert.IsNotNull(second.ScriptsElement);
    }

    [TestMethod]
    public void Libraries_AreNamedOnceInOrder()
    {
        using var run = new Run();

        Assert.AreEqual("Forms|Inline|Standard|Tools|python/tools", string.Join("|", run.Read(Signed("#x")).Libraries));
    }

    [TestMethod]
    [DataRow("META-INF/manifest.xml")]
    [DataRow("Pictures/x.bin")]
    [DataRow("")]
    public void ASignatureOfSomethingThatIsNotKept_IsLeftOutWithPS2334(string other)
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Signed("Basic/script-lc.xml", other));

        byte[] saved = run.Write(macros, out bool isKept);

        Assert.IsFalse(isKept);
        Assert.IsNull(Text(saved, "META-INF/macrosignatures.xml"));
        Assert.AreEqual(Module, Text(saved, "Basic/Standard/My Module.xml"));
        Assert.HasCount(1, run.Codes.Where(static code => code == "PS2334").ToArray());
    }

    [TestMethod]
    public void ChangedMacros_LoseTheirSignature()
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Signed("Basic/script-lc.xml"));
        OdfMacros changed = macros.WithFiles([macros.Files[0], macros.Files[1] with { Content = run.Blobs.Add("other"u8) }]);

        Assert.IsTrue(macros.IsUnchanged);
        Assert.IsFalse(changed.IsUnchanged);
        byte[] saved = run.Write(changed, out bool isKept);

        Assert.IsFalse(isKept);
        Assert.AreEqual("other", Text(saved, "Basic/Standard/My Module.xml"));
        Assert.IsNull(Text(saved, "META-INF/macrosignatures.xml"));
        Assert.Contains("PS2334", run.Codes);
    }

    [TestMethod]
    [DataRow("not xml")]
    [DataRow("<a/>")]
    public void AnUnreadableSignature_IsLeftOut(string signature)
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Package(string.Empty, ("Basic/script-lc.xml", Libraries), ("META-INF/macrosignatures.xml", signature)));

        _ = run.Write(macros, out bool isKept);

        Assert.IsFalse(isKept);
        Assert.Contains("PS2334", run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ARC-021")]
    public void AnotherFormat_GetsNoMacros_AndEachKindIsReportedOnce()
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Signed("Basic/script-lc.xml"));

        OdfMacroPreserver.ReportDropped(macros, run.Scope.Diagnostics);
        OdfMacroPreserver.ReportDropped(macros, run.Scope.Diagnostics);

        string[] messages = [.. run.Sink.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == "PS0102").Select(static diagnostic => diagnostic.Message)];
        Assert.HasCount(5, messages);
        Assert.IsFalse(messages.Any(static message => message.Contains("Standard", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ADocumentWithoutMacros_HasNone()
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Package("<office:scripts/><office:font-face-decls/><office:body/>", ("Other/x.xml", "<a/>")));

        Assert.IsFalse(macros.IsPresent);
        OdfMacroPreserver.ReportDropped(macros, run.Scope.Diagnostics);
        Assert.DoesNotContain("PS0102", run.Codes);
    }

    [TestMethod]
    public void AScriptElementAfterOtherChildren_IsFound_AndOneInTheBodyIsNot()
    {
        using var run = new Run();
        byte[] package = Package(string.Empty);

        Assert.IsNotNull(run.Read(package, Content("<office:font-face-decls><a/></office:font-face-decls><office:meta/>" + Scripts)).ScriptsElement);
        Assert.IsNull(run.Read(package, Content("<office:body>" + Scripts + "</office:body>")).ScriptsElement);
    }

    [TestMethod]
    public void ADamagedLibraryList_IsKept_AndTheDirectoriesStillNameTheLibraries()
    {
        using var run = new Run();
        OdfMacros macros = run.Read(Package(string.Empty, ("Basic/script-lc.xml", "<broken"), ("Basic/Standard/M.xml", Module)));

        Assert.AreEqual("Standard", Assert.ContainsSingle(macros.Libraries));
        Assert.AreEqual("<broken", Text(run.Write(macros, out _), "Basic/script-lc.xml"));
        Assert.Contains("PS2305", run.Codes);
    }
}
