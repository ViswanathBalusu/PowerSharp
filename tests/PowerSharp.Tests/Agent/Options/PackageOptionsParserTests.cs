// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Options;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Options;

/// <summary>Tests of <see cref="PackageOptionsParser"/> (T06.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-501")]
public sealed class PackageOptionsParserTests
{
    private static readonly PackageDeckFacts s_small = new(40, 1_000_000, 2_000_000, static () => []);

    private static OpError Refused(string json, PackageDeckFacts? deck = null)
    {
        Assert.IsNull(PackageOptionsParser.Parse(JsonElement.Parse(json), deck, out IReadOnlyList<OpError> errors));
        return errors.Single();
    }

    [TestMethod]
    public void EveryOption_IsMapped_AndAMissingOneKeepsItsDefault()
    {
        PackageWriteOptions options = PackageOptionsParser.Parse(
            JsonElement.Parse("""{"zip64":"always","compressionLevel":9,"conformance":"strict","allowContentLoss":true}"""), s_small, out IReadOnlyList<OpError> errors)!;
        PackageWriteOptions initial = PackageOptionsParser.Parse(JsonElement.Parse("{}"), s_small, out _)!;

        Assert.IsEmpty(errors);
        Assert.AreEqual(new PackageWriteOptions { Zip64 = Zip64Mode.Always, CompressionLevel = 9, Conformance = ConformanceClass.Strict }, options);
        Assert.AreEqual(new PackageWriteOptions(), initial);
        PptxSaveOptions save = PackageOptionsParser.Apply(options, new PptxSaveOptions());
        Assert.AreEqual(OoxmlConformance.Strict, save.Conformance);
        Assert.AreEqual(Zip64Mode.Always, save.Zip64);
        Assert.AreEqual(CompressionLevel.SmallestSize, save.Compression);
        Assert.AreEqual(CompressionLevel.NoCompression, PackageOptionsParser.Apply(new PackageWriteOptions { CompressionLevel = 0 }, save).Compression);
    }

    [TestMethod]
    [DataRow("10")]
    [DataRow("-1")]
    [DataRow("2.5")]
    [DataRow("99999999999")]
    public void ALevelOutOfRange_IsPsa0601(string level)
    {
        OpError error = Refused("{\"compressionLevel\":" + level + "}");

        Assert.AreEqual("PSA0601", error.Code);
        Assert.AreEqual("/compressionLevel", error.JsonPointer);
        Assert.AreEqual("0 to 9", error.Expected.Single());
        Assert.AreEqual(level, error.Found);
        Assert.AreEqual("6 is the default; 0 stores without compression.", error.Hint);
    }

    [TestMethod]
    [DataRow(65_535L, 1L, 1L)]
    [DataRow(10L, 0xFFFF_FFFFL, 1L)]
    [DataRow(10L, 1L, 0xFFFF_FFFFL)]
    public void NeverWithADeckThatNeedsZip64_IsPsa0602(long entries, long largest, long stored)
    {
        OpError error = Refused("""{"zip64":"never"}""", new PackageDeckFacts(entries, largest, stored, static () => []));

        Assert.AreEqual("PSA0602", error.Code);
        Assert.AreEqual("/zip64", error.JsonPointer);
        CollectionAssert.AreEqual((string[])["ifNecessary", "always"], error.Expected.ToArray());
        Assert.AreEqual("Use ifNecessary.", error.Hint);
        Assert.IsNotNull(PackageOptionsParser.Parse(JsonElement.Parse("""{"zip64":"never"}"""), s_small, out _));
    }

    [TestMethod]
    public void StrictWithContentThatItCannotHold_IsPsa0603_AndListsTheKinds()
    {
        using Presentation deck = ObjectDecks.Load(StrictConstraintsTests.DeckWithVml());
        var facts = PackageDeckFacts.Of(deck);

        OpError error = Refused("""{"conformance":"strict"}""", facts);

        Assert.AreEqual("PSA0603", error.Code);
        Assert.AreEqual("/conformance", error.JsonPointer);
        Assert.AreEqual("allowContentLoss: true", error.Expected.Single());
        Assert.Contains("vmlDrawing", error.Hint!);
        Assert.IsNotNull(PackageOptionsParser.Parse(JsonElement.Parse("""{"conformance":"strict","allowContentLoss":true}"""), facts, out _));
        Assert.IsNotNull(PackageOptionsParser.Parse(JsonElement.Parse("""{"conformance":"transitional"}"""), facts, out _));
    }

    [TestMethod]
    [DataRow("""{"zip46":"always"}""", "/zip46", "Did you mean zip64?")]
    [DataRow("""{"zip64":"allways"}""", "/zip64", "Did you mean always?")]
    [DataRow("""{"conformance":"Strict"}""", "/conformance", "Did you mean strict?")]
    [DataRow("""{"compresionlevel":3}""", "/compresionlevel", "Did you mean compressionLevel?")]
    [DataRow("""{"zip64":true}""", "/zip64", "Use one of the listed values.")]
    [DataRow("""{"compressionLevel":"6"}""", "/compressionLevel", "6 is the default; 0 stores without compression.")]
    [DataRow("""{"allowContentLoss":1}""", "/allowContentLoss", "Use true or false.")]
    [DataRow("""{"a/b~c\u202e":1}""", "/a~1b~0c\\u202E", null)]
    [DataRow("[]", "", null)]
    public void AnUnknownNameOrValue_IsPsa0604_WithTheNearestName(string json, string place, string? hint)
    {
        OpError error = Refused(json);

        Assert.AreEqual("PSA0604", error.Code);
        Assert.AreEqual(place, error.JsonPointer);
        Assert.AreNotEqual(0, error.Expected.Count);
        if (hint is not null)
        {
            Assert.AreEqual(hint, error.Hint);
        }
    }

    [TestMethod]
    [DataRow("{\"zip64\":\"~\"}", "/zip64")]
    [DataRow("{\"compressionLevel\":[\"~\"]}", "/compressionLevel")]
    [DataRow("{\"~\":1}", "")]
    [DataRow("\"~\"", "")]
    [DataRow("{\"zip64\":\"\\ud800\"}", "/zip64")]
    [DataRow("{\"\\ud800\":1}", "")]
    public void TextThatIsNotUnicode_IsPsa0604(string json, string at)
    {
        // The tilde stands for a byte that UTF-8 does not have.
        byte[] bytes = [.. System.Text.Encoding.UTF8.GetBytes(json).Select(static value => value == (byte)'~' ? (byte)0xFF : value)];
        using var document = JsonDocument.Parse(bytes);

        Assert.IsNull(PackageOptionsParser.Parse(document.RootElement, s_small, out IReadOnlyList<OpError> errors));

        Assert.AreEqual(("PSA0604", at, "(not valid Unicode text)"), (errors.Single().Code, errors[0].JsonPointer, errors[0].Found));
    }

    [TestMethod]
    public void ThePublishedSchema_AcceptsWhatTheParserAccepts()
    {
        Assert.IsTrue(AgentSchemas.TryGetText(PackageOptionsParser.SchemaName, out string? text));
        using var document = JsonDocument.Parse(text);
        var schema = JsonSchemaValidator.Create(document.RootElement);

        foreach (string zip64 in PackageOptionsParser.Zip64Names)
        {
            foreach (string conformance in PackageOptionsParser.ConformanceNames)
            {
                Assert.IsTrue(schema.Validate(JsonElement.Parse("{\"zip64\":\"" + zip64 + "\",\"conformance\":\"" + conformance + "\",\"compressionLevel\":0,\"allowContentLoss\":false}")).IsValid);
            }
        }

        foreach (string wrong in (string[])["""{"zip64":"x"}""", """{"conformance":"x"}""", """{"compressionLevel":10}""", """{"other":1}"""])
        {
            Assert.IsFalse(schema.Validate(JsonElement.Parse(wrong)).IsValid, wrong);
        }
    }
}
