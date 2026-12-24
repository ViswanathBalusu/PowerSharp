// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// Validation of the OpenDocument files that PowerSharp writes against the RELAX NG schemas of OASIS (T23.22.01, spec 23 TR-ODP-007): every deck of the PPTX corpus in each
/// edition, with and without extensions, as a package and as a flat file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ODP-007")]
[Requirement("FR-ODP-430")]
[Requirement("FR-ODP-431")]
public sealed class OdfSchemaValidationTests
{
    private const int ShownErrors = 40;

    private const string Minimal = """
        <office:document-content xmlns:office="urn:oasis:names:tc:opendocument:xmlns:office:1.0" xmlns:text="urn:oasis:names:tc:opendocument:xmlns:text:1.0"
          xmlns:draw="urn:oasis:names:tc:opendocument:xmlns:drawing:1.0" xmlns:x="urn:example" office:version="1.3">
          <office:body><office:presentation><draw:page draw:master-page-name="Default">{0}</draw:page></office:presentation></office:body>
        </office:document-content>
        """;

    /// <summary>The manifest ID of each PPTX file that a consumer opens without a repair.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void DeckOfTheCorpus_IsValidInEveryEdition(string id)
    {
        OdfSchemaValidation.RequireSchemas();
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var presentation = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        var errors = new SortedSet<string>(StringComparer.Ordinal);
        foreach (OdfVersion version in Enum.GetValues<OdfVersion>())
        {
            foreach (OdfExtensions extensions in (OdfExtensions[])[OdfExtensions.None, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip])
            {
                var options = new OdpSaveOptions { Version = version, Extensions = extensions };
                foreach (DocumentFormat format in version == OdfVersion.Odf13 ? (DocumentFormat[])[DocumentFormat.Odp, DocumentFormat.Fodp] : [DocumentFormat.Odp])
                {
                    using var output = new MemoryStream();
                    presentation.Save(output, format, new SaveOptions { Odp = options });
                    OdfInteropOutput.Keep("corpus", $"{id}-{version}-{(extensions == OdfExtensions.None ? "strict" : "extended")}.{(format == DocumentFormat.Fodp ? "fodp" : "odp")}", output.ToArray());
                    errors.UnionWith(OdfSchemaValidation.Validate(output.ToArray(), extensions == OdfExtensions.None).Select(error => $"{version} {extensions} {format} {error}"));
                }
            }
        }

        Assert.IsEmpty(errors, $"{id}: {errors.Count} schema errors:\n{string.Join("\n", errors.Take(ShownErrors))}");
    }

    // The control of FR-ODP-431: a document that breaks the schema does not pass.
    [TestMethod]
    [DataRow("<draw:frame draw:nonsense=\"1\"/>", "/@drawing:nonsense: the attribute is not allowed here")]
    [DataRow("<draw:oval/>", "the element is not allowed here")]
    [DataRow("<draw:frame xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" svg:width=\"2 miles\"/>", "the value '2 miles' is not valid")]
    [DataRow("<draw:connector/>loose", "the text 'loose' is not allowed")]
    [DataRow("<draw:g><draw:param/></draw:g>", "the element is not allowed here")]
    public void BrokenDocument_IsReported(string content, string expected)
    {
        OdfSchemaValidation.RequireSchemas();

        IReadOnlyList<string> errors = OdfSchemaValidation.Validate(Document(content));

        Assert.IsTrue(errors.Any(error => error.Contains(expected, StringComparison.Ordinal)), string.Join("\n", errors));
    }

    [TestMethod]
    [DataRow("<draw:custom-shape x:mark=\"1\"><text:p>a<x:run>b</x:run></text:p></draw:custom-shape>")]
    [DataRow("<x:data><draw:nonsense/></x:data>")]
    public void ForeignContent_IsRemovedAndAnErrorInAStrictDocumentOnly(string content)
    {
        OdfSchemaValidation.RequireSchemas();

        Assert.IsEmpty(OdfSchemaValidation.Validate(Document(content)));
        Assert.IsTrue(OdfSchemaValidation.Validate(Document(content), isStrict: true).All(static error => error.Contains("foreign content", StringComparison.Ordinal)));
        Assert.IsNotEmpty(OdfSchemaValidation.Validate(Document(content), isStrict: true));
    }

    private static byte[] Document(string content)
    {
        return System.Text.Encoding.UTF8.GetBytes(Minimal.Replace("{0}", content, StringComparison.Ordinal));
    }
}
