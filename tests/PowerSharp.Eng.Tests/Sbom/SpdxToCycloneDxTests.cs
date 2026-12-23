// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Eng.Sbom;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Sbom;

/// <summary>
/// T02.06.04 (FR-PLT-044): packages carry a valid SPDX 2.2 manifest, and <c>powersharp-eng sbom-convert</c> derives a valid
/// CycloneDX 1.6 document with components, purls, licenses, hashes and the dependency graph.
/// </summary>
[TestClass]
public sealed class SpdxToCycloneDxTests
{
    // Root package "Fixture.Lib" with one file; the tool lists it a second time beside its two dependencies.
    private const string Spdx = """
        {
          "spdxVersion": "SPDX-2.2",
          "dataLicense": "CC0-1.0",
          "SPDXID": "SPDXRef-DOCUMENT",
          "name": "Fixture.Lib 1.0.0",
          "documentNamespace": "http://spdx.org/spdxdocs/Fixture.Lib/1.0.0/abc",
          "creationInfo": { "created": "2026-01-02T03:04:05Z", "creators": [ "Organization: Fixture", "Tool: Microsoft.SBOMTool-4.1.13" ] },
          "documentDescribes": [ "SPDXRef-RootPackage" ],
          "files": [
            {
              "fileName": "./lib/net10.0/Fixture.Lib.dll",
              "SPDXID": "SPDXRef-File-dll",
              "checksums": [ { "algorithm": "SHA256", "checksumValue": "1e8d3611040cd363a9f11c44e557bae2a73f7820d96c93aecb3a639577afa951" } ],
              "licenseConcluded": "NOASSERTION",
              "licenseInfoInFiles": [ "NOASSERTION" ],
              "copyrightText": "NOASSERTION"
            }
          ],
          "packages": [
            {
              "name": "Alpha", "SPDXID": "SPDXRef-Alpha", "versionInfo": "2.0.0", "downloadLocation": "NOASSERTION", "copyrightText": "NOASSERTION", "licenseConcluded": "NOASSERTION", "licenseDeclared": "NOASSERTION",
              "externalRefs": [ { "referenceCategory": "PACKAGE-MANAGER", "referenceType": "purl", "referenceLocator": "pkg:nuget/Alpha@2.0.0" } ]
            },
            {
              "name": "Beta", "SPDXID": "SPDXRef-Beta", "versionInfo": "3.1.0", "downloadLocation": "NOASSERTION", "copyrightText": "NOASSERTION", "licenseConcluded": "NOASSERTION", "licenseDeclared": "NOASSERTION",
              "externalRefs": [ { "referenceCategory": "PACKAGE-MANAGER", "referenceType": "purl", "referenceLocator": "pkg:nuget/Beta@3.1.0" } ]
            },
            {
              "name": "Fixture.Lib", "SPDXID": "SPDXRef-Self", "versionInfo": "1.0.0", "downloadLocation": "NOASSERTION", "copyrightText": "NOASSERTION", "licenseConcluded": "NOASSERTION", "licenseDeclared": "NOASSERTION",
              "externalRefs": [ { "referenceCategory": "PACKAGE-MANAGER", "referenceType": "purl", "referenceLocator": "pkg:nuget/Fixture.Lib@1.0.0" } ]
            },
            {
              "name": "Fixture.Lib", "SPDXID": "SPDXRef-RootPackage", "versionInfo": "1.0.0", "downloadLocation": "NOASSERTION", "copyrightText": "NOASSERTION", "licenseConcluded": "NOASSERTION", "licenseDeclared": "NOASSERTION",
              "supplier": "Organization: Fixture"
            }
          ],
          "relationships": [
            { "spdxElementId": "SPDXRef-DOCUMENT", "relationshipType": "DESCRIBES", "relatedSpdxElement": "SPDXRef-RootPackage" },
            { "spdxElementId": "SPDXRef-RootPackage", "relationshipType": "DEPENDS_ON", "relatedSpdxElement": "SPDXRef-Alpha" },
            { "spdxElementId": "SPDXRef-RootPackage", "relationshipType": "DEPENDS_ON", "relatedSpdxElement": "SPDXRef-Self" }
          ]
        }
        """;

    private static readonly byte[] s_hash = new byte[64];
    private static readonly string[] s_components = ["pkg:nuget/Alpha@2.0.0", "pkg:nuget/Beta@3.1.0", "pkg:nuget/Gamma@4.0.0"];
    private static readonly string[] s_rootEdges = ["pkg:nuget/Alpha@2.0.0", "pkg:nuget/Gamma@4.0.0"];
    private static readonly string[] s_alphaEdges = ["pkg:nuget/Beta@3.1.0"];

    [TestMethod]
    public void Convert_AFixtureManifest_WritesComponentsPurlsEdgesLicensesAndHashesThatMatchTheSchema()
    {
        using var folder = new TempFolder();
        WriteCachedPackage(folder.Path, "Alpha", "2.0.0", "<license type=\"expression\">Apache-2.0</license><dependencies><dependency id=\"Beta\" version=\"3.1.0\" /></dependencies>");
        using var spdx = JsonDocument.Parse(Spdx);
        NuspecInfo nuspec = new("MIT", null, false, [new PackageDependency("Gamma", "4.0.0")]);

        byte[] bytes = new SpdxToCycloneDx(folder.Path).Convert(spdx.RootElement, nuspec, new string('a', 64));

        using var document = JsonDocument.Parse(bytes);
        JsonElement root = document.RootElement;
        Assert.AreEqual(string.Empty, string.Join('\n', SbomSchemas.Validate(SbomSchemas.CycloneDx16, root)));
        Assert.AreEqual("1.6", root.GetProperty("specVersion").GetString());

        JsonElement component = root.GetProperty("metadata").GetProperty("component");
        Assert.AreEqual("pkg:nuget/Fixture.Lib@1.0.0", component.GetProperty("purl").GetString());
        Assert.AreEqual("MIT", component.GetProperty("licenses")[0].GetProperty("expression").GetString());
        Assert.AreEqual(new string('a', 64), component.GetProperty("hashes")[0].GetProperty("content").GetString());
        Assert.AreEqual("lib/net10.0/Fixture.Lib.dll", component.GetProperty("components")[0].GetProperty("name").GetString());

        JsonElement[] components = [.. root.GetProperty("components").EnumerateArray()];
        CollectionAssert.AreEqual(
            s_components,
            components.Select(static c => c.GetProperty("purl").GetString()).ToArray());
        Assert.AreEqual("Apache-2.0", components[0].GetProperty("licenses")[0].GetProperty("expression").GetString());
        Assert.AreEqual("SHA-512", components[0].GetProperty("hashes")[0].GetProperty("alg").GetString());
        Assert.AreEqual(Convert.ToHexStringLower(s_hash), components[0].GetProperty("hashes")[0].GetProperty("content").GetString());

        var edges = root.GetProperty("dependencies").EnumerateArray().ToDictionary(
            static d => d.GetProperty("ref").GetString()!,
            static d => d.GetProperty("dependsOn").EnumerateArray().Select(static e => e.GetString()!).ToArray());
        CollectionAssert.AreEqual(s_rootEdges, edges["pkg:nuget/Fixture.Lib@1.0.0"]);
        CollectionAssert.AreEqual(s_alphaEdges, edges["pkg:nuget/Alpha@2.0.0"]);

        // The result depends on the inputs alone.
        CollectionAssert.AreEqual(bytes, new SpdxToCycloneDx(folder.Path).Convert(spdx.RootElement, nuspec, new string('a', 64)));
    }

    [TestMethod]
    public void Validate_ADocumentThatBreaksTheSchema_ReportsTheViolation()
    {
        using var spdx = JsonDocument.Parse(Spdx);
        using var broken = JsonDocument.Parse(Spdx.Replace("\"CC0-1.0\",", "7, \"extra\": true,", StringComparison.Ordinal));
        using var bom = JsonDocument.Parse("""{ "bomFormat": "CycloneDX", "specVersion": "1.6", "components": [ { "name": "x", "type": "parcel" } ] }""");

        Assert.AreEqual(string.Empty, string.Join('\n', SbomSchemas.Validate(SbomSchemas.Spdx22, spdx.RootElement)));
        Assert.HasCount(2, SbomSchemas.Validate(SbomSchemas.Spdx22, broken.RootElement));
        Assert.Contains("/components/0/type", string.Join('\n', SbomSchemas.Validate(SbomSchemas.CycloneDx16, bom.RootElement)));
    }

    [TestMethod]
    public void Validate_ASchemaWithAnUnsupportedKeyword_Throws()
    {
        Draft7SchemaValidator validator = new();
        using var schema = JsonDocument.Parse("""{ "patternProperties": {} }""");
        validator.Add("s.json", schema.RootElement);
        using var instance = JsonDocument.Parse("{}");

        Assert.ThrowsExactly<NotSupportedException>(() => validator.Validate("s.json", instance.RootElement));
    }

    [TestMethod]
    public void SbomConvert_OfAPackageWithoutAManifest_ReportsAFinding()
    {
        using var folder = new TempFolder();
        string package = Path.Combine(folder.Path, "Empty.1.0.0.nupkg");
        using (ZipArchive zip = ZipFile.Open(package, ZipArchiveMode.Create))
        {
            using Stream stream = zip.CreateEntry("Empty.nuspec").Open();
            stream.Write(Encoding.UTF8.GetBytes("<package><metadata><id>Empty</id><version>1.0.0</version></metadata></package>"));
        }

        (int exit, string output) = Run("sbom-convert", package, "--output", Path.Combine(folder.Path, "out"));

        Assert.AreEqual(1, exit, output);
        Assert.Contains("no _manifest/spdx_2.2/manifest.spdx.json", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_EmbedsAValidManifest_AndSbomConvertWritesAValidCycloneDxDocument()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();
        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);
        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        Assert.Contains("SBOM: SPDX 2.2 manifest embedded", pack.AllOutput);
        string output = Path.Combine(repository.Root, "sbom");

        (int exit, string log) = Run("sbom-convert", repository.PackageFolder, "--output", output);

        Assert.AreEqual(0, exit, log);
        using var document = JsonDocument.Parse(File.ReadAllBytes(Directory.GetFiles(output, "*.cdx.json").Single()));
        Assert.AreEqual(PackableRepository.DefaultPackageName, document.RootElement.GetProperty("metadata").GetProperty("component").GetProperty("name").GetString());
    }

    private static (int Exit, string Output) Run(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int exit = CommandDispatcher.CreateDefault().Run(args, output, error);
        return (exit, output.ToString() + error);
    }

    private static void WriteCachedPackage(string folder, string id, string version, string metadata)
    {
        string directory = Path.Combine(folder, id.ToLowerInvariant(), version);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, id.ToLowerInvariant() + ".nuspec"), $"<package><metadata>{metadata}</metadata></package>");
        File.WriteAllText(Path.Combine(directory, id.ToLowerInvariant() + "." + version + ".nupkg.sha512"), Convert.ToBase64String(s_hash));
    }
}
