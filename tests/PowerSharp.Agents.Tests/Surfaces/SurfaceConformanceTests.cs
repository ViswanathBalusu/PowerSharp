// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Surfaces;

/// <summary>Every surface that the host makes is valid A2UI 1.0 (T41.11.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-007")]
[Requirement("FR-AGT-301")]
public sealed class SurfaceConformanceTests
{
    public static IEnumerable<object[]> Surfaces =>
        [.. SurfaceSamples.Kinds.Select(kind => new object[] { kind, true }), .. SurfaceSamples.Reports.Select(kind => new object[] { kind, false })];

    [TestMethod]
    [DynamicData(nameof(Surfaces))]
    public void Surface_IsValid_AndEveryReferenceLeadsSomewhere(string kind, bool isQuestion)
    {
        A2uiSurface surface = isQuestion ? A2uiSurface.OfInteraction(SurfaceSamples.Question(kind)) : SurfaceSamples.Report(kind);
        A2uiSchema.AssertSurface(surface.Messages);
        JsonElement message = Assert.ContainsSingle(surface.Messages.EnumerateArray());
        Assert.AreEqual("1.0", message.GetProperty("version").GetString());
        JsonElement created = message.GetProperty("createSurface");
        Assert.AreEqual(A2uiSurface.BasicCatalogId, created.GetProperty("catalogId").GetString());

        // A tree with one root in which every component is a child once.
        var components = created.GetProperty("components").EnumerateArray().ToList();
        string[] ids = [.. components.Select(component => component.GetProperty("id").GetString()!)];
        CollectionAssert.AllItemsAreUnique(ids);
        string[] children = [.. components.SelectMany(ChildrenOf)];
        CollectionAssert.AreEquivalent(ids, (string[])["root", .. children]);

        // What is shown is in the data from the start; only what somebody has to fill in may be missing.
        JsonElement data = created.GetProperty("dataModel");
        foreach (JsonElement component in components.Where(component => component.TryGetProperty("text", out _) || component.TryGetProperty("label", out _)))
        {
            JsonElement text = component.TryGetProperty("text", out JsonElement own) ? own : component.GetProperty("label");
            if (text.ValueKind == JsonValueKind.Object && text.GetProperty("@path").GetString() is ['/', ..] path)
            {
                Assert.AreEqual(JsonValueKind.String, path.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(data, Step).ValueKind, path);
            }
        }
    }

    [TestMethod]
    public void BasicCatalog_IsTheOneThatTheSurfacesName()
    {
        Assert.AreEqual(A2uiSurface.BasicCatalogId, JsonElement.Parse(A2uiSchema.Read("catalog.json")).GetProperty("catalogId").GetString());
    }

    [TestMethod]
    public void Fixtures_AreThoseOfTheRevision()
    {
        string revision = Encoding.UTF8.GetString(A2uiSchema.Read("REVISION.md"));
        foreach (string file in (string[])["agent_to_renderer.json", "agent_to_renderer_list.json", "catalog.json", "common_types.json", "renderer_capabilities.json", "renderer_to_agent.json"])
        {
            Assert.Contains("`" + file + "`", revision);
            Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(A2uiSchema.Read(file))), revision, file);
        }
    }

    [TestMethod]
    public void Validator_FindsWhatIsWrong()
    {
        string good = A2uiSurface.OfInteraction(SurfaceSamples.Question("input")).Messages.GetRawText();
        foreach ((string from, string to) in ((string, string)[])[("\"version\":\"1.0\"", "\"version\":\"0.9\""), ("\"component\":\"CheckBox\"", "\"component\":\"Magic\""), ("\"variant\":\"number\"", "\"variant\":\"digits\""), ("\"@path\":\"/title\"", "\"@call\":4"), ("\"id\":\"sendButton\"", "\"id\":\"send button\"")])
        {
            Assert.Contains(from, good);
            _ = Assert.ThrowsExactly<AssertFailedException>(() => A2uiSchema.AssertSurface(JsonElement.Parse(good.Replace(from, to, StringComparison.Ordinal))), to);
        }
    }

    private static IEnumerable<string> ChildrenOf(JsonElement component)
    {
        if (component.TryGetProperty("child", out JsonElement child))
        {
            yield return child.GetString()!;
        }

        if (component.TryGetProperty("children", out JsonElement children))
        {
            foreach (string id in children.ValueKind == JsonValueKind.Array ? children.EnumerateArray().Select(item => item.GetString()!) : [children.GetProperty("componentId").GetString()!])
            {
                yield return id;
            }
        }
    }

    private static JsonElement Step(JsonElement value, string name)
    {
        return value.ValueKind == JsonValueKind.Array ? value[int.Parse(name, System.Globalization.CultureInfo.InvariantCulture)] : value.GetProperty(name);
    }
}
