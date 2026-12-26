// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Schemas;

/// <summary>The options of a save as PPT that an agent gives (T22.25.03). The save tool has the path of <c>PSA2203</c>: SessionToolTests of the MCP server.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-502")]
[Requirement("FR-PPT-503")]
public sealed class PptSaveOptionsSchemaTests
{
    [TestMethod]
    public void TheSchema_HasEveryOptionButThoseOfTheHost()
    {
        Assert.IsTrue(AgentSchemas.TryGetText(PptSaveOptionsSchema.SchemaName, out string? text));
        var schema = JsonElement.Parse(text);

        string[] expected = [.. typeof(PptSaveOptions).GetProperties()
            .Where(static property => property.Name is not (nameof(PptSaveOptions.MediaLinks) or nameof(PptSaveOptions.ReportCollector)) && property.DeclaringType == typeof(PptSaveOptions) && property.CanWrite)
            .Select(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
            .Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, schema.GetProperty("properties").EnumerateObject().Select(static property => property.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void EveryOption_IsRead()
    {
        var json = JsonElement.Parse(
            """
            {"rootStorageClassId":"00000000-0000-0000-0000-000000000001","writeRoundTripRecords":false,"writeLegacyAnimation":false,"compressMetafiles":false,
             "compressEmbeddedStorages":false,"writeThumbnail":false,"embedFonts":true,"preserveDowngradedOoxml":true,"lossPolicy":"fail"}
            """);

        Assert.IsTrue(PptSaveOptionsSchema.TryRead(json, out PreviewConversionOptions? options, out IReadOnlyList<OpError> errors));

        Assert.IsEmpty(errors);
        Assert.AreEqual(
            new PptSaveOptions
            {
                RootStorageClassId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                WriteRoundTripRecords = false,
                WriteLegacyAnimation = false,
                CompressMetafiles = false,
                CompressEmbeddedStorages = false,
                WriteThumbnail = false,
                EmbedFonts = true,
                PreserveDowngradedOoxml = true,
                LossPolicy = ConversionLossPolicy.Fail,
            },
            PreviewConversionOperations.ToOptions(options));
    }

    [TestMethod]
    [DataRow("""{"rootStorageClassId":"x"}""", "/rootStorageClassId")]
    [DataRow("""{"rootStorageClassId":1}""", "/rootStorageClassId")]
    [DataRow("""{"writeRoundTripRecords":1}""", "/writeRoundTripRecords")]
    [DataRow("""{"writeLegacyAnimation":"true"}""", "/writeLegacyAnimation")]
    [DataRow("""{"compressMetafiles":0}""", "/compressMetafiles")]
    [DataRow("""{"compressEmbeddedStorages":[]}""", "/compressEmbeddedStorages")]
    [DataRow("""{"writeThumbnail":{}}""", "/writeThumbnail")]
    [DataRow("""{"embedFonts":"no"}""", "/embedFonts")]
    [DataRow("""{"preserveDowngradedOoxml":2}""", "/preserveDowngradedOoxml")]
    [DataRow("""{"lossPolicy":"ignore"}""", "/lossPolicy")]
    [DataRow("""{"mediaLinks":true}""", "/mediaLinks")]
    public void AWrongValue_IsPsa2202_WithItsPlace(string json, string place)
    {
        Assert.IsFalse(PptSaveOptionsSchema.TryRead(JsonElement.Parse(json), out _, out IReadOnlyList<OpError> errors));

        OpError error = errors[0];
        Assert.AreEqual("PSA2202", error.Code);
        Assert.AreEqual(place, error.JsonPointer);
        Assert.IsTrue(error.Expected.Count > 0 || place == "/mediaLinks");
        Assert.IsNotNull(error.Found);
    }
}
