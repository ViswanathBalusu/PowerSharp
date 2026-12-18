// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// <see cref="ElementRef"/> in JSON (T38.01.01, FR-AIX-104, NFR-AIX-003): the canonical string through a source-generated context, also as a
/// dictionary key, and strict reading with the error position.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-104")]
[Requirement("NFR-AIX-003")]
public sealed class ElementRefJsonConverterTests
{
    private static readonly ElementRef s_shape = ElementRef.Parse("slide:257/shape:4");

    [TestMethod]
    public void Context_UsesTheConverterOfTheAttribute()
    {
        Assert.IsInstanceOfType<ElementRefJsonConverter>(RefJsonTestContext.Default.ElementRef.Converter);
    }

    [TestMethod]
    public void Serialize_WritesTheCanonicalString()
    {
        var value = ElementRef.Parse("slide:257/shape:4/text@10..25");

        string json = JsonSerializer.Serialize(value, RefJsonTestContext.Default.ElementRef);

        Assert.AreEqual("\"slide:257/shape:4/text@10..25\"", json);
        Assert.AreEqual(value, JsonSerializer.Deserialize(json, RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    public void Serialize_RefBuiltFromParts_WritesTheSameString()
    {
        var value = new ElementRef(RefScope.Slide(258), RefStep.Shape(3), RefStep.Create(RefStepKind.Chart), RefStep.WithKey(RefStepKind.Axis, "secondaryValue"));

        Assert.AreEqual("\"slide:258/shape:3/chart/axis:secondaryValue\"", JsonSerializer.Serialize(value, RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    public void Serialize_NodeKeyWithBraces_IsNotEscaped()
    {
        var value = ElementRef.Parse("slide:257/shape:6/node:{5A2E7C1B-03F4}");

        Assert.AreEqual("\"slide:257/shape:6/node:{5A2E7C1B-03F4}\"", JsonSerializer.Serialize(value, RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    public void Holder_RoundTripsPropertiesNullListsAndDictionaryKeys()
    {
        var holder = new RefJsonHolder(
            s_shape,
            null,
            [ElementRef.Deck, ElementRef.Parse("notesMaster"), ElementRef.Parse("image:1a2b3c4d")],
            new Dictionary<ElementRef, int> { [s_shape] = 2, [ElementRef.Parse("slide:257/comment:3")] = 5 });

        string json = JsonSerializer.Serialize(holder, RefJsonTestContext.Default.RefJsonHolder);

        Assert.AreEqual(
            "{\"target\":\"slide:257/shape:4\",\"optional\":null,\"many\":[\"deck\",\"notesMaster\",\"image:1a2b3c4d\"],"
                + "\"counts\":{\"slide:257/shape:4\":2,\"slide:257/comment:3\":5}}",
            json);

        RefJsonHolder? back = JsonSerializer.Deserialize(json, RefJsonTestContext.Default.RefJsonHolder);
        Assert.IsNotNull(back);
        Assert.AreEqual(holder.Target, back.Target);
        Assert.IsNull(back.Optional);
        CollectionAssert.AreEqual(holder.Many.ToArray(), back.Many.ToArray());
        CollectionAssert.AreEquivalent(holder.Counts.ToArray(), back.Counts.ToArray());
    }

    [TestMethod]
    public void Deserialize_Null_IsANullRef()
    {
        Assert.IsNull(JsonSerializer.Deserialize("null", RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    public void Deserialize_EscapedString_IsUnescapedFirst()
    {
        Assert.AreEqual(s_shape, JsonSerializer.Deserialize("\"slide:257\\/shape:\\u0034\"", RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    [DataRow("\"slide:257/shape:x\"", "position 16")]
    [DataRow("\"Slide:257\"", "position 0")]
    [DataRow("\"\"", "empty")]
    [DataRow("\" slide:257\"", "position 0")]
    public void Deserialize_MalformedString_ThrowsJsonExceptionWithThePosition(string json, string reason)
    {
        JsonException exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, RefJsonTestContext.Default.ElementRef));

        Assert.Contains(reason, exception.Message);
    }

    [TestMethod]
    [DataRow("257")]
    [DataRow("true")]
    [DataRow("{}")]
    [DataRow("[\"deck\"]")]
    public void Deserialize_NotAString_ThrowsJsonException(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, RefJsonTestContext.Default.ElementRef));
    }

    [TestMethod]
    public void Deserialize_MalformedDictionaryKey_ThrowsJsonException()
    {
        const string Json = "{\"target\":\"deck\",\"optional\":null,\"many\":[],\"counts\":{\"slide:01\":1}}";

        JsonException exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(Json, RefJsonTestContext.Default.RefJsonHolder));

        Assert.Contains("leading zero", exception.Message);
    }
}

/// <summary>A contract with refs in every position the agent schemas use: a property, a nullable property, a list and dictionary keys.</summary>
/// <param name="Target">A required ref.</param>
/// <param name="Optional">An optional ref.</param>
/// <param name="Many">A list of refs.</param>
/// <param name="Counts">A map keyed by refs.</param>
internal sealed record RefJsonHolder(ElementRef Target, ElementRef? Optional, IReadOnlyList<ElementRef> Many, Dictionary<ElementRef, int> Counts);

/// <summary>The source-generated context of the tests: no reflection-based serialization.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ElementRef))]
[JsonSerializable(typeof(RefJsonHolder))]
internal sealed partial class RefJsonTestContext : JsonSerializerContext;
