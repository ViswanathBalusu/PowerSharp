// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>Tests of <see cref="OdfPackageValidator"/> (T23.22.02, FR-ODP-432): a package that keeps the rules has no finding, and one that breaks a rule has that one.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-432")]
public sealed class OdfPackageValidatorTests
{
    private const string Mimetype = "application/vnd.oasis.opendocument.presentation";
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" office:version=\"1.3\"";

    private const string Content =
        "<office:document-content " + Namespaces + "><office:automatic-styles><style:style style:name=\"gr1\" style:family=\"graphic\"/></office:automatic-styles>"
        + "<office:body><office:presentation><draw:page draw:name=\"A\" draw:master-page-name=\"M\"><draw:rect draw:style-name=\"gr1\"/></draw:page></office:presentation></office:body></office:document-content>";

    private const string Styles =
        "<office:document-styles " + Namespaces + "><office:styles/><office:master-styles><style:master-page style:name=\"M\"/></office:master-styles></office:document-styles>";

    private static string Manifest(string files = "", string root = Mimetype)
    {
        return "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + root + "\"/>"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>"
            + "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>" + files + "</manifest:manifest>";
    }

    private static byte[] Package(string content = Content, string styles = Styles, string? manifest = null, CompressionLevel mimetype = CompressionLevel.NoCompression, bool isFirst = true, string? extra = null)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (isFirst)
            {
                Add(archive, "mimetype", Mimetype, mimetype);
            }

            Add(archive, "content.xml", content);
            Add(archive, "styles.xml", styles);
            if (extra is not null)
            {
                Add(archive, extra, "x");
            }

            Add(archive, "META-INF/manifest.xml", manifest ?? Manifest());
            if (!isFirst)
            {
                Add(archive, "mimetype", Mimetype, mimetype);
            }
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive archive, string path, string text, CompressionLevel level = CompressionLevel.Optimal)
    {
        using Stream entry = archive.CreateEntry(path, level).Open();
        entry.Write(Encoding.UTF8.GetBytes(text));
    }

    private static void AssertFinds(string rule, byte[] package)
    {
        IReadOnlyList<string> findings = OdfPackageValidator.Validate(package);
        Assert.IsTrue(findings.Any(finding => finding.StartsWith(rule + ":", StringComparison.Ordinal)), rule + " is not in: " + string.Join("; ", findings));
    }

    [TestMethod]
    public void Validate_GoodPackage_FindsNothing()
    {
        IReadOnlyList<string> findings = OdfPackageValidator.Validate(Package());

        Assert.IsEmpty(findings, string.Join("; ", findings));
    }

    [TestMethod]
    public void Validate_Mimetype_MustBeFirstStoredAndKnown()
    {
        AssertFinds("mimetype.first", Package(isFirst: false));
        AssertFinds("mimetype.stored", Package(mimetype: CompressionLevel.Optimal));
        AssertFinds("manifest.root", Package(manifest: Manifest(root: "application/zip")));
    }

    [TestMethod]
    public void Validate_Manifest_MustListWhatIsThere()
    {
        const string Missing = "<manifest:file-entry manifest:full-path=\"Pictures/a.png\" manifest:media-type=\"image/png\"/>";

        AssertFinds("manifest.incomplete", Package(extra: "Pictures/a.png"));
        AssertFinds("manifest.dangling", Package(manifest: Manifest(Missing)));
        AssertFinds("manifest.unique", Package(manifest: Manifest(Missing + Missing)));
        AssertFinds("manifest.mediaType", Package(manifest: Manifest(Missing.Replace("image/png", "image/jpeg", StringComparison.Ordinal)), extra: "Pictures/a.png"));
    }

    [TestMethod]
    public void Validate_Version_MustBeThere()
    {
        AssertFinds("version.missing", Package(content: Content.Replace("office:version=\"1.3\"", string.Empty, StringComparison.Ordinal)));
        AssertFinds("version.missing", Package(manifest: Manifest().Replace("manifest:version=\"1.3\"", string.Empty, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Validate_Names_MustBeUniqueAndResolve()
    {
        const string Style = "<style:style style:name=\"gr1\" style:family=\"graphic\"/>";
        const string Page = "<draw:page draw:name=\"A\" draw:master-page-name=\"M\"/>";

        AssertFinds("style.unique", Package(content: Content.Replace(Style, Style + Style, StringComparison.Ordinal)));
        AssertFinds("style.dangling", Package(content: Content.Replace(Style, string.Empty, StringComparison.Ordinal)));
        AssertFinds("page.unique", Package(content: Content.Replace("</office:presentation>", Page + "</office:presentation>", StringComparison.Ordinal)));
        AssertFinds("page.master", Package(content: Content.Replace("draw:master-page-name=\"M\"", "draw:master-page-name=\"N\"", StringComparison.Ordinal)));
        AssertFinds("master.unique", Package(styles: Styles.Replace("<style:master-page style:name=\"M\"/>", "<style:master-page style:name=\"M\"/><style:master-page style:name=\"M\"/>", StringComparison.Ordinal)));
        AssertFinds("link.dangling", Package(content: Content.Replace("<draw:rect ", "<draw:rect xlink:href=\"Pictures/none.png\" ", StringComparison.Ordinal)));
    }
}
