// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>The forms for the questions of the host (T41.11.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-300")]
[Requirement("FR-AGT-302")]
[Requirement("FR-AGT-304")]
public sealed class InteractionSurfaceTests
{
    public static IEnumerable<object[]> Kinds => SurfaceSamples.Kinds.Select(kind => new object[] { kind });

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void Question_HasItsGoldenSurface_AndTheSameBytesEachTime(string kind)
    {
        var surface = A2uiSurface.OfInteraction(SurfaceSamples.Question(kind));
        Snapshot.Match(ToGolden(surface), kind);
        var again = A2uiSurface.OfInteraction(SurfaceSamples.Question(kind));
        Assert.AreEqual(surface.Messages.GetRawText(), again.Messages.GetRawText());
        Assert.AreEqual(surface.PlainText, again.PlainText);
        Assert.AreEqual(SurfaceSamples.Id, surface.SurfaceId);
        Assert.AreEqual(SurfaceSamples.Id, surface.InteractionId);
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void TextOfOthers_IsOnlyInTheData(string kind)
    {
        string structure = StructureOf(A2uiSurface.OfInteraction(SurfaceSamples.Question(kind)));
        foreach (string hostile in SurfaceSamples.Hostile)
        {
            var surface = A2uiSurface.OfInteraction(SurfaceSamples.Question(kind, _ => hostile));
            Assert.AreEqual(structure, StructureOf(surface), "The components do not depend on what somebody wrote.");
            Assert.Contains(hostile, StringsOf(surface.Messages[0].GetProperty("createSurface").GetProperty("dataModel")));
            Assert.Contains(hostile, surface.PlainText);
            A2uiSchema.AssertSurface(surface.Messages);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public void InputsAndButtons_HaveAccessibleNames_AndNothingComesFromElsewhere(string kind)
    {
        var surface = A2uiSurface.OfInteraction(SurfaceSamples.Question(kind));
        foreach ((string id, JsonElement component) in SurfaceSamples.ComponentsOf(surface))
        {
            string type = component.GetProperty("component").GetString()!;
            Assert.Contains(type, (string[])["Text", "Column", "Row", "List", "Button", "TextField", "CheckBox", "ChoicePicker"], id);
            if (type is "Button" or "TextField" or "CheckBox" or "ChoicePicker")
            {
                Assert.IsTrue(component.GetProperty("@accessibility").TryGetProperty("label", out _), id);
            }
        }

        string structure = StructureOf(surface);
        Assert.DoesNotContain("@call", structure);
        Assert.DoesNotContain("functionCall", structure);
        Assert.DoesNotContain("http", structure);
    }

    internal static string ToGolden(A2uiSurface surface)
    {
        var golden = new JsonObject { ["plainText"] = new JsonArray([.. surface.PlainText.Split('\n').Select(line => (JsonNode)line)]), ["messages"] = JsonNode.Parse(surface.Messages.GetRawText()) };
        return golden.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n";
    }

    private static string StructureOf(A2uiSurface surface)
    {
        return surface.Messages[0].GetProperty("createSurface").GetProperty("components").GetRawText();
    }

    private static List<string> StringsOf(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => [value.GetString()!],
            JsonValueKind.Array => [.. value.EnumerateArray().SelectMany(StringsOf)],
            JsonValueKind.Object => [.. value.EnumerateObject().SelectMany(member => StringsOf(member.Value))],
            _ => [],
        };
    }
}
