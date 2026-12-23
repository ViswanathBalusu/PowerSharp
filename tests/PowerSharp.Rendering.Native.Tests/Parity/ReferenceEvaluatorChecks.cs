// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Tests.Raster.Conformance;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// The colors of the core at 1,000 points of each scene of sweep gradients and composite operators, compared with the reference evaluator and the reference compositor of S03.14
/// within one 8-bit step (T26.19.04, FR-NAT-055, FR-NAT-062).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("RR-NAT-002")]
public sealed class ReferenceEvaluatorChecks
{
    private const int Points = 1_000;

    public static IEnumerable<object[]> Scenes =>
        from info in ConformanceScenes.All
        where info.Name.StartsWith("paint-sweep-", StringComparison.Ordinal) || info.Name.StartsWith("composite-operator-", StringComparison.Ordinal)
        select new object[] { info.Name };

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_AtRandomPoints_IsWithinOneStepOfTheReference(string name)
    {
        const int dpi = 96;
        ConformanceScene scene = ConformanceScenes.Load(name);
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        RgbaImage image = SceneReference.Render(scene.List, dpi, new RecordingFactory(api));
        Assert.AreEqual(PsStatus.Ok, api.Renders.Single().Status, api.Renders[0].Error);
        var reference = new SceneReference(scene.List, dpi);
        var random = new Random(26_19_04);
        int compared = 0;
        for (int i = 0; i < Points * 10 && compared < Points; i++)
        {
            int x = random.Next(image.Width);
            int y = random.Next(image.Height);
            if (reference.Difference(image, x, y) is { } difference)
            {
                compared++;
                Assert.IsLessThanOrEqualTo(1, difference, $"at {x}, {y}");
            }
        }

        Assert.AreEqual(Points, compared);
    }
}
