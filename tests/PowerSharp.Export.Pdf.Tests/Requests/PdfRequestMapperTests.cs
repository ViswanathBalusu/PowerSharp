// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Pdf.Requests;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Requests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-482")]
[Requirement("FR-PDF-493")]
public sealed class PdfRequestMapperTests
{
    // What a request does not have on purpose: the export request itself has the first four, the host gives the others.
    private static readonly string[] s_notInRequests =
    [
        "Pages", "Layout", "SlideFrame", "Rendering", "Extension", "Runtime", "Encryption.UserPassword", "Encryption.OwnerPassword", "Encryption.Random", "Signature",
    ];

    // One value for every member that differs from the default.
    private const string Everything = """
        {
          "compliance":"pdf-2.0","pagePerBuildStep":true,
          "fonts":{"embedding":"full","embedCommonFontsForAscii":false,"additionalCommonFamilies":["Example Sans"],"restricted":"error","syntheticStyles":"outlines","colorGlyphs":false},
          "images":{"jpegQuality":60,"sufficientResolution":150,"compression":"jpeg","passThroughJpeg":false,"transparentColor":{"color":"#FFFFFF","tolerance":4},"metafilesAsPng":true,"metafileRasterDpi":200,"rasterIslandDpi":150,"invisibleTextOverIslands":false},
          "compression":{"contentStreams":"none","level":"smallest","objectStreams":false,"maxObjectsPerObjectStream":50},
          "navigation":{"outlines":"none","outlineFallbackTitle":"Page {0}","outlineOpen":false,"pageLabels":false,"links":false,"namedDestinations":true,"displayDocTitle":false,"pageTransitions":true,"commentsAsAnnotations":true,"pageMode":"useNone"},
          "metadata":{"title":"T","author":"A","subject":"S","keywords":"K","creator":"C","producer":"P","created":"2026-01-02T03:04:05Z","modified":"2026-01-03T03:04:05Z","language":"en-US","writeXmp":false,"includeCustomProperties":true,"documentId":"0f8fad5b-d9cb-469f-a165-70867728950e"},
          "accessibility":{"tagged":false,"actualTextForRtl":false,"tagNotesAsAside":false,"mathMLForFormulas":false,"layoutAttributes":false},
          "attachments":{"embedOleData":true,"fileAttachmentAnnotations":true},
          "encryption":{"algorithm":"aes-128","userPasswordRef":"vault:a","permissions":["print","copy"],"encryptMetadata":false}
        }
        """;

    [TestMethod]
    public void EveryOption_HasAMemberInTheRequest_ThatSetsIt()
    {
        PdfExportOptions options = Map(Everything, out List<OpError> errors);
        Assert.IsEmpty(errors, string.Join('\n', errors));
        var missing = new List<string>();
        Compare(options, new PdfExportOptions(), string.Empty, missing);
        Compare(options.Encryption!, new PdfEncryptionOptions(), "Encryption.", missing);
        Assert.IsEmpty(missing, "An option without a member in PdfExportRequest, or one that the mapper leaves out: " + string.Join(", ", missing));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("""{"fonts":{},"images":{},"compression":{},"navigation":{},"metadata":{},"accessibility":{},"attachments":{}}""")]
    public void MissingMembers_KeepTheDefaults(string? json)
    {
        var errors = new List<OpError>();
        PdfExportOptions options = PdfRequestMapper.Map(json is null ? null : JsonElement.Parse(json), out _, errors);
        Assert.IsEmpty(errors);
        Assert.AreEqual(new PdfExportOptions { Fonts = options.Fonts, Runtime = options.Runtime, Rendering = options.Rendering }, options);
        Assert.AreEqual(new PdfFontOptions { AdditionalCommonFamilies = options.Fonts.AdditionalCommonFamilies }, options.Fonts);
    }

    [TestMethod]
    public void NullResolution_KeepsEveryPixel()
    {
        Assert.IsNull(Map("""{"images":{"sufficientResolution":null}}""", out _).Images.SufficientResolution);
        Assert.IsNotNull(Map("""{"images":{"jpegQuality":80}}""", out _).Images.SufficientResolution);
    }

    [TestMethod]
    [DataRow("""{"images":{"jpegQuality":0}}""", "/pdf/images/jpegQuality")]
    [DataRow("""{"images":{"sufficientResolution":1}}""", "/pdf/images/sufficientResolution")]
    [DataRow("""{"images":{"metafileRasterDpi":10}}""", "/pdf/images/metafileRasterDpi")]
    [DataRow("""{"images":{"rasterIslandDpi":5000}}""", "/pdf/images/rasterIslandDpi")]
    [DataRow("""{"images":{"transparentColor":{"color":"#000000","tolerance":65}}}""", "/pdf/images/transparentColor/tolerance")]
    [DataRow("""{"compression":{"maxObjectsPerObjectStream":0}}""", "/pdf/compression/maxObjectsPerObjectStream")]
    [DataRow("""{"signature":{"certificateRef":"x","reservedContentsBytes":1}}""", "/pdf/signature/reservedContentsBytes")]
    public void ValueOutsideItsRange_IsRefusedWithItsPlace(string json, string place)
    {
        AssertError(json, PsaCodes.ValueOutOfRange, place);
    }

    [TestMethod]
    [DataRow("""{"complience":"pdf-1.7"}""", "/pdf/complience")]
    [DataRow("""{"compliance":"pdf-9"}""", "/pdf/compliance")]
    [DataRow("""{"fonts":{"embedding":"all"}}""", "/pdf/fonts/embedding")]
    [DataRow("""{"fonts":{"additionalCommonFamilies":[" "]}}""", "/pdf/fonts/additionalCommonFamilies/0")]
    [DataRow("""{"images":{"transparentColor":{"color":"white"}}}""", "/pdf/images/transparentColor/color")]
    [DataRow("""{"navigation":{"outlineFallbackTitle":"{0} {0}"}}""", "/pdf/navigation/outlineFallbackTitle")]
    [DataRow("""{"metadata":{"language":"english please"}}""", "/pdf/metadata/language")]
    [DataRow("""{"encryption":{"algorithm":"des","userPasswordRef":"a"}}""", "/pdf/encryption/algorithm")]
    [DataRow("""{"encryption":{}}""", "/pdf/encryption")]
    [DataRow("""{"signature":{"certificateRef":"x","level":"b-x"}}""", "/pdf/signature/level")]
    [DataRow("""{"signature":{"certificateRef":"x","digest":"md5"}}""", "/pdf/signature/digest")]
    public void WrongMember_IsRefusedWithItsPlace(string json, string place)
    {
        AssertError(json, PsaCodes.SchemaViolation, place);
    }

    [TestMethod]
    public void PartsThatDoNotGoTogether_AreLeftToTheProfile()
    {
        PdfExportOptions options = Map("""{"compliance":"pdfa-1b+pdfua-2"}""", out List<OpError> errors);
        Assert.IsEmpty(errors);
        Assert.ThrowsExactly<PdfExportException>(() => PdfExport.ResolveProfile(options));
    }

    private static void AssertError(string json, string code, string place)
    {
        _ = Map(json, out List<OpError> errors);
        Assert.HasCount(1, errors, string.Join('\n', errors));
        Assert.AreEqual(code, errors[0].Code, errors[0].ToString());
        Assert.AreEqual(place, errors[0].JsonPointer);
    }

    private static PdfExportOptions Map(string json, out List<OpError> errors)
    {
        errors = [];
        return PdfRequestMapper.Map(JsonElement.Parse(json), out _, errors);
    }

    private static void Compare(object made, object standard, string prefix, List<string> missing)
    {
        foreach (PropertyInfo property in made.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string name = prefix + property.Name;
            if (s_notInRequests.Contains(name) || name == "Encryption")
            {
                continue;
            }

            object? value = property.GetValue(made);
            object? before = property.GetValue(standard);
            if (value is not null && before is not null && prefix.Length == 0 && property.PropertyType.Name.EndsWith("Options", StringComparison.Ordinal))
            {
                Compare(value, before, name + ".", missing);
            }
            else if (Equals(value, before))
            {
                missing.Add(name);
            }
        }
    }
}
