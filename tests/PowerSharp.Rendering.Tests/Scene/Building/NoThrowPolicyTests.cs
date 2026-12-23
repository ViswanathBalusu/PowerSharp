// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Building;

/// <summary>Limits are registered, nothing throws for one bad element, and the scene reads only through the options (FR-SCN-510..513, T24.19.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NoThrowPolicyTests
{
    [TestMethod]
    [Requirement("FR-SCN-512")]
    public void AnElementThatFails_IsSkippedWithPs2414_AndThePageCompletes()
    {
        using var scene = new TestSceneEnvironment(slides: 1)
        {
            Builder = new SceneBuilder(SceneComponents.Default with
            {
                Fill = new TestPart(static element =>
                {
                    if (element.Shape.Name == "bad")
                    {
                        throw new ArithmeticException("test");
                    }
                }),
            }),
        };
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        _ = TestSceneEnvironment.AddBox(shapes, "first");
        _ = TestSceneEnvironment.AddBox(shapes, "bad", x: 110);
        _ = TestSceneEnvironment.AddBox(shapes, "last", x: 220);

        ScenePage page = scene.BuildSlide(0);

        scene.Sink.AssertCodes("PS2414");
        string text = TestSceneEnvironment.Text(page);
        Assert.IsNotNull(text);
        Assert.HasCount(2, page.Metrics.Elements);
    }

    [TestMethod]
    [Requirement("FR-SCN-511")]
    public void TheRegistry_HasEverySceneCode()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "eng", "diagnostics", "registry.json")))
        {
            folder = folder.Parent;
        }

        Assert.IsNotNull(folder);
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName, "eng", "diagnostics", "registry.json")));
        HashSet<string> codes = [.. Codes(registry.RootElement)];

        foreach (int number in Enumerable.Range(2401, 14))
        {
            Assert.Contains(FormattableString.Invariant($"PS{number}"), codes);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-510")]
    public void SceneLimits_AreTheCatalogLimits()
    {
        ResourceLimits server = ResourceLimits.Server;

        Assert.AreEqual(64L, Convert.ToInt64(server.Get(LimitIds.MaxGroupDepth), null));
        Assert.AreEqual(100_000L, Convert.ToInt64(server.Get(LimitIds.MaxShapesPerSlide), null));
        Assert.AreEqual(1_000_000L, Convert.ToInt64(server.Get(LimitIds.MaxSceneCommandsPerPage), null));
        Assert.AreEqual(1L, Convert.ToInt64(server.Get(LimitIds.MaxZoomDepth), null));
        Assert.AreEqual(new SceneLimits(64, 100_000, 1_000_000, 1), SceneLimits.Default);
    }

    [TestMethod]
    [Requirement("FR-SCN-513")]
    public void TheSceneAsksOnlyTheResolverForOutsideBytes()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = PictureScene.AddPicture(scene, new PictureFill(new Blip(link: new Uri("https://example.invalid/a.png")), mode: new StretchMode(null)));
        var resolver = new RecordingResolver();

        _ = scene.BuildSlide(0, new RenderOptions { Resources = resolver });

        Assert.AreEqual("https://example.invalid/a.png", string.Join(' ', resolver.Seen));
    }

    private static IEnumerable<string> Codes(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.NameEquals("code") && property.Value.ValueKind == JsonValueKind.String)
                {
                    yield return property.Value.GetString()!;
                }

                foreach (string code in Codes(property.Value))
                {
                    yield return code;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                foreach (string code in Codes(item))
                {
                    yield return code;
                }
            }
        }
    }

    private sealed class RecordingResolver : IResourceResolver
    {
        public List<string> Seen { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Seen.Add(request.Target);
            return ValueTask.FromResult((ResourceResolution)new ResourceResolution.Provided(ResourceContent.FromBytes(new byte[] { 1 }, "image/png")));
        }
    }
}
