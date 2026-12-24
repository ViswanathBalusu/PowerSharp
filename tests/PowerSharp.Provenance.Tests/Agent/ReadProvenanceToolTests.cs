// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Disclosure;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Shapes;

namespace PowerSharp.Provenance.Tests.Agent;

/// <summary>Tests of the tool and of the DeckView summary (T40.24.02, FR-ENH-164, FR-ENH-900, FR-ENH-908).</summary>
[TestClass]
public sealed class ReadProvenanceToolTests
{
    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    public void EachImage_HasItsResult()
    {
        using Presentation deck = Deck();

        using var answer = JsonDocument.Parse(ReadProvenanceTool.Run(deck, s_trusting));

        AssertFits(answer.RootElement, JsonElement.Parse(ReadProvenanceTool.OutputSchema), "$");
        JsonElement root = answer.RootElement;
        Assert.AreEqual(4, root.GetProperty("imageCount").GetInt32());
        JsonElement[] images = [.. root.GetProperty("images").EnumerateArray()];
        Assert.HasCount(3, images, "An image without a word about its origin is not listed.");
        JsonElement valid = images.Single(static image => image.GetProperty("status").GetString() == "valid");
        Assert.AreEqual("trusted", valid.GetProperty("trust").GetString());
        Assert.AreEqual("CN=Test signer", valid.GetProperty("signer").GetString());
        Assert.IsTrue(valid.GetProperty("aiGenerated").GetBoolean());
        JsonElement invalid = images.Single(static image => image.GetProperty("status").GetString() == "invalid");
        Assert.IsFalse(invalid.TryGetProperty("signer", out _));
        Assert.IsFalse(invalid.GetProperty("aiGenerated").GetBoolean());
        JsonElement marked = images.Single(static image => image.GetProperty("status").GetString() == "none");
        Assert.IsTrue(marked.GetProperty("aiGenerated").GetBoolean());
        JsonElement record = root.GetProperty("aiRecords").EnumerateArray().Single();
        Assert.AreEqual("model-1", record.GetProperty("model").GetString());
        Assert.AreEqual("imageGenerated", record.GetProperty("changes")[0].GetProperty("kind").GetString());
        Assert.AreEqual("none", root.GetProperty("deck").GetProperty("status").GetString());
    }

    [TestMethod]
    public void TheTool_DoesNotChangeTheDeck()
    {
        using Presentation deck = Deck();
        long version = deck.Version;

        string first = ReadProvenanceTool.Run(deck, s_trusting);

        Assert.AreEqual(first, ReadProvenanceTool.Run(deck, s_trusting));
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void TheView_HasASummary_AtFullLevelOnly()
    {
        using Presentation deck = Deck();
        DeckViewContributors contributors = new ProvenanceDeckViewContributor(s_trusting).WithDefaults();

        string full = deck.Describe(new DescribeOptions(DetailLevel.Full) { Contributors = contributors }).ToJson();
        string style = deck.Describe(new DescribeOptions(DetailLevel.Style) { Contributors = contributors }).ToJson();

        using var json = JsonDocument.Parse(full);
        Assert.AreEqual(
            """{"manifest":false,"status":"none","validImages":1,"trustedImages":1,"invalidImages":1,"aiGeneratedImages":2,"aiGeneratedSlides":1}""",
            Find(json.RootElement, "provenance").GetRawText());
        Assert.DoesNotContain("provenance", style);
    }

    private static Presentation Deck()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        byte[] tampered = SignedImages.Png();
        tampered[^20] ^= 1;
        _ = Add(slide, SignedImages.Png());
        _ = Add(slide, tampered);
        _ = Add(slide, SignedImages.Unsigned(1));
        PictureFrame made = Add(slide, SignedImages.Unsigned(2));
        _ = AiContentMarking.Mark(deck, new AiChangeSet("addImage", "model-1", new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero), [new AiChange(ElementRef.Of(made), AiChangeKind.ImageGenerated)]));
        return deck;
    }

    private static PictureFrame Add(Slide slide, byte[] image)
    {
        var bounds = new Rect2D(Length.Zero, Length.Zero, Length.FromInches(1), Length.FromInches(1));
        return slide.Shapes.Shapes.AddPicture(slide.Presentation!.Images.Add(image).Reference, bounds);
    }

    private static JsonElement Find(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.NameEquals(name))
                {
                    return property.Value;
                }

                JsonElement inside = Find(property.Value, name);
                if (inside.ValueKind != JsonValueKind.Undefined)
                {
                    return inside;
                }
            }
        }

        return default;
    }

    // The keywords that the schema of the tool uses.
    private static void AssertFits(JsonElement value, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("enum", out JsonElement allowed))
        {
            Assert.IsTrue(allowed.EnumerateArray().Any(item => item.GetString() == value.GetString()), path);
            return;
        }

        switch (schema.GetProperty("type").GetString())
        {
            case "object":
                JsonElement properties = schema.GetProperty("properties");
                foreach (JsonElement required in schema.GetProperty("required").EnumerateArray())
                {
                    Assert.IsTrue(value.TryGetProperty(required.GetString()!, out _), path + " needs " + required.GetString());
                }

                foreach (JsonProperty property in value.EnumerateObject())
                {
                    Assert.IsTrue(properties.TryGetProperty(property.Name, out JsonElement inner), path + " has " + property.Name);
                    AssertFits(property.Value, inner, path + "." + property.Name);
                }

                break;
            case "array":
                foreach (JsonElement item in value.EnumerateArray())
                {
                    AssertFits(item, schema.GetProperty("items"), path + "[]");
                }

                break;
            case "string":
                Assert.AreEqual(JsonValueKind.String, value.ValueKind, path);
                break;
            case "integer":
                Assert.AreEqual(JsonValueKind.Number, value.ValueKind, path);
                break;
            default:
                Assert.IsTrue(value.ValueKind is JsonValueKind.True or JsonValueKind.False, path);
                break;
        }
    }
}
