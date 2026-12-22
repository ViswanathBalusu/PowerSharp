// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Zip;
using PowerSharp.Testing;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of <see cref="PptxSaveRequest"/> (T21.15.02, FR-PPTX-301).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-301")]
public sealed class PptxSaveRequestTests
{
    // The members of the options that a request leaves out, with the reason in the remarks of the request.
    private static readonly string[] s_leftOut = ["PictureCompression", "ZipTimestamp"];

    public static IEnumerable<(string Json, DocumentFormat Format)> Formats()
    {
        yield return ("pptx", DocumentFormat.Pptx);
        yield return ("pptm", DocumentFormat.Pptm);
        yield return ("ppsx", DocumentFormat.Ppsx);
        yield return ("ppsm", DocumentFormat.Ppsm);
        yield return ("potx", DocumentFormat.Potx);
        yield return ("potm", DocumentFormat.Potm);
        yield return ("xml", DocumentFormat.PptxFlatXml);
    }

    // Every value of section 12.2, and of the options that joined the record after it.
    public static IEnumerable<(string Json, PptxSaveOptions Expected)> Values()
    {
        yield return ("\"conformance\":\"asLoaded\"", new PptxSaveOptions { Conformance = OoxmlConformance.AsLoaded });
        yield return ("\"conformance\":\"transitional\"", new PptxSaveOptions { Conformance = OoxmlConformance.Transitional });
        yield return ("\"conformance\":\"strict\"", new PptxSaveOptions { Conformance = OoxmlConformance.Strict });
        yield return ("\"conformance\":\"ecma376First\"", new PptxSaveOptions { Conformance = OoxmlConformance.Ecma376First });
        yield return ("\"thumbnail\":\"preserve\"", new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Preserve });
        yield return ("\"thumbnail\":\"regenerateWhenAvailable\"", new PptxSaveOptions { Thumbnail = ThumbnailPolicy.RegenerateWhenAvailable });
        yield return ("\"thumbnail\":\"regenerate\"", new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Regenerate });
        yield return ("\"thumbnail\":\"remove\"", new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Remove });
        yield return ("\"forceRewrite\":true", new PptxSaveOptions { ForceRewrite = true });
        yield return ("\"partNaming\":\"preserve\"", new PptxSaveOptions { PartNaming = PartNamingPolicy.Preserve });
        yield return ("\"partNaming\":\"normalize\"", new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize });
        yield return ("\"macros\":\"dropWithWarning\"", new PptxSaveOptions { Macros = MacroPolicy.DropWithWarning });
        yield return ("\"macros\":\"fail\"", new PptxSaveOptions { Macros = MacroPolicy.Fail });
        yield return ("\"strictContent\":\"fail\"", new PptxSaveOptions { StrictContent = StrictContentPolicy.Fail });
        yield return ("\"discardImageEditingData\":true", new PptxSaveOptions { DiscardImageEditingData = true });
        yield return ("\"mathFallback\":\"picture\"", new PptxSaveOptions { MathFallback = MathFallbackPolicy.Picture });
        yield return ("\"mathFallback\":\"linearText\"", new PptxSaveOptions { MathFallback = MathFallbackPolicy.LinearText });
        yield return ("\"mathFallback\":\"none\"", new PptxSaveOptions { MathFallback = MathFallbackPolicy.None });
        yield return ("\"smartArtDrawing\":\"regenerate\"", new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.Regenerate });
        yield return ("\"smartArtDrawing\":\"keepStale\"", new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.KeepStale });
        yield return ("\"smartArtDrawing\":\"omit\"", new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.Omit });
        yield return ("\"zip64\":\"ifNecessary\"", new PptxSaveOptions { Zip64 = Zip64Mode.IfNecessary });
        yield return ("\"zip64\":\"always\"", new PptxSaveOptions { Zip64 = Zip64Mode.Always });
        yield return ("\"zip64\":\"never\"", new PptxSaveOptions { Zip64 = Zip64Mode.Never });
        yield return ("\"compression\":\"optimal\"", new PptxSaveOptions { Compression = CompressionLevel.Optimal });
        yield return ("\"compression\":\"fastest\"", new PptxSaveOptions { Compression = CompressionLevel.Fastest });
        yield return ("\"compression\":\"smallestSize\"", new PptxSaveOptions { Compression = CompressionLevel.SmallestSize });
        yield return ("\"compression\":\"noCompression\"", new PptxSaveOptions { Compression = CompressionLevel.NoCompression });
    }

    [TestMethod]
    [DynamicData(nameof(Formats))]
    public void TryParse_EachFormat_IsTheDocumentFormat(string json, DocumentFormat format)
    {
        PptxSaveRequest request = Parse("{\"format\":\"" + json + "\"}");

        Assert.AreEqual(format, request.Format);
        Assert.AreEqual(new PptxSaveOptions(), request.ToOptions());
        Assert.IsEmpty(request.Validate());
        Assert.AreEqual("{\"format\":\"" + json + "\"}", request.ToJson());
    }

    [TestMethod]
    [DynamicData(nameof(Values))]
    public void TryParse_EachValue_IsTheOption(string json, PptxSaveOptions expected)
    {
        PptxSaveRequest request = Parse("{\"format\":\"pptx\"," + json + "}");

        Assert.AreEqual(expected, request.ToOptions());
        Assert.IsEmpty(request.Validate());
        Assert.AreEqual(request, Parse(request.ToJson()));
        Assert.AreEqual(expected, PptxSaveRequest.From(DocumentFormat.Pptx, expected).ToOptions());
    }

    [TestMethod]
    public void Members_AreOneToOneWithTheOptions()
    {
        string[] options = [.. typeof(PptxSaveOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static p => p.Name + ":" + (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType).Name).Order(StringComparer.Ordinal)];
        string[] request =
        [
            .. typeof(PptxSaveRequest).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static p => p.Name != nameof(PptxSaveRequest.Format))
                .Select(static p => p.Name + ":" + Nullable.GetUnderlyingType(p.PropertyType)!.Name)
                .Order(StringComparer.Ordinal),
        ];

        CollectionAssert.AreEqual(options.Where(static o => !s_leftOut.Contains(o.Split(':')[0])).ToArray(), request);
        Assert.HasCount(s_leftOut.Length, options.Where(static o => s_leftOut.Contains(o.Split(':')[0])));
    }

    [TestMethod]
    [DataRow("{}", "/format")]
    [DataRow("{\"format\":\"odp\"}", "/format")]
    [DataRow("{\"format\":\"PPTX\"}", "/format")]
    [DataRow("{\"format\":0}", "/format")]
    [DataRow("{\"format\":\"pptx\",\"macros\":1}", "/macros")]
    [DataRow("{\"format\":\"pptx\",\"macros\":\"keep\"}", "/macros")]
    [DataRow("{\"format\":\"pptx\",\"forceRewrite\":\"yes\"}", "/forceRewrite")]
    [DataRow("{\"format\":\"pptx\",\"unknown\":1}", null)]
    [DataRow("[]", "")]
    [DataRow("{", "")]
    [DataRow("{\"format\":\"pptx\",\"format\":\"pptm\"}", "")]
    public void TryParse_TextThatTheSchemaRefuses_ReturnsTheErrors(string json, string? at)
    {
        Assert.IsFalse(PptxSaveRequest.TryParse(json, out PptxSaveRequest? request, out IReadOnlyList<OpError> errors));

        Assert.IsNull(request);
        Assert.IsNotEmpty(errors);
        Assert.IsTrue(errors.All(static e => e.Code.StartsWith("PSA38", StringComparison.Ordinal)), string.Join(' ', errors));
        if (at is not null)
        {
            Assert.AreEqual(at, errors[0].JsonPointer);
        }
    }

    [TestMethod]
    [DataRow("thumbnail", "preserve")]
    [DataRow("zip64", "always")]
    [DataRow("compression", "fastest")]
    public void Validate_OptionThatFlatXmlHasNoUseFor_IsPSA2102(string member, string value)
    {
        OpError error = Parse("{\"format\":\"xml\",\"" + member + "\":\"" + value + "\"}").Validate().Single();

        Assert.AreEqual("PSA2102", error.Code);
        Assert.AreEqual("/" + member, error.JsonPointer);
        Assert.AreEqual(value, error.Found);
        StringAssert.Contains(error.Message, member, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_FormatOfAnotherFamily_IsPSA2102()
    {
        OpError error = new PptxSaveRequest { Format = DocumentFormat.Odp }.Validate().Single();

        Assert.AreEqual("PSA2102", error.Code);
        Assert.AreEqual("/format", error.JsonPointer);
        Assert.AreEqual("pptx pptm ppsx ppsm potx potm xml", string.Join(' ', error.Expected));
    }

    [TestMethod]
    [DataRow("pptx", "fail", true, true)]
    [DataRow("ppsx", "fail", true, true)]
    [DataRow("potx", "fail", true, true)]
    [DataRow("xml", "fail", true, true)]
    [DataRow("pptm", "fail", true, false)]
    [DataRow("pptx", "dropWithWarning", true, false)]
    [DataRow("pptx", "fail", false, false)]
    public void Validate_MacrosThatTheFormatCannotKeep_IsPSA2101(string format, string macros, bool hasMacros, bool isError)
    {
        using var presentation = Presentation.Create();
        if (hasMacros)
        {
            presentation.VbaProject = new VbaProject();
        }

        PptxSaveRequest request = Parse("{\"format\":\"" + format + "\",\"macros\":\"" + macros + "\"}");

        IReadOnlyList<OpError> errors = request.Validate(presentation);

        Assert.AreEqual(isError ? "PSA2101 /macros" : string.Empty, string.Join(' ', errors.Select(static e => e.Code + " " + e.JsonPointer)));
        Assert.IsEmpty(request.Validate());
    }

    private static PptxSaveRequest Parse(string json)
    {
        Assert.IsTrue(PptxSaveRequest.TryParse(json, out PptxSaveRequest? request, out IReadOnlyList<OpError> errors), string.Join(' ', errors));
        return request;
    }
}
