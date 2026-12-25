// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Raster.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// Every conformance scene, at each of its resolutions, and the typical slide with the compositing kernels forced to each width (T25.14.08, TR-RAS-011, RR-RAS-012). The surfaces are compared
/// with those of the scalar kernels and with the committed hashes of <c>tests/scenes/golden/hashes.json</c>, so that the legs of the Tier 1 platforms compare with each other too.
/// </summary>
/// <remarks>
/// A width that the processor does not have is drawn and compared all the same, because its fallback has to be right. The test then ends as skipped and says why, so that a report shows
/// which widths a leg has really used.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[TestCategory(TestCategories.Slow)]
[Requirement("TR-RAS-011")]
[Requirement("RR-RAS-012")]
public sealed class SimdEquivalenceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    [Timeout(TestTimeouts.Slow)]
    public void EverySurface_WithAForcedWidth_IsThatOfTheScalarKernels(int width)
    {
        (string Name, int Dpi)[] pages =
        [
            .. ConformanceScenes.All.SelectMany(static scene => scene.Dpis.Select(dpi => (scene.Name, dpi))),
            .. ConformanceScenes.Dpis.Select(static dpi => (SceneRenders.TypicalSlide, dpi)),
        ];
        var failures = new ConcurrentBag<string>();
        var kernels = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        _ = Parallel.ForEach(pages, new ParallelOptions { MaxDegreeOfParallelism = 4 }, page =>
        {
            using var forced = new SceneRenders([page.Name], width);
            ManagedRasterBackend backend = forced.CreateBackend();
            using RenderedImage actual = forced.Draw(backend, page.Name, page.Dpi);
            string label = string.Create(CultureInfo.InvariantCulture, $"{page.Dpi}/{page.Name}");
            _ = kernels.TryAdd(backend.Simd.Describe(), true);

            if (page.Name != SceneRenders.TypicalSlide && SceneRenders.Hash(actual) != SceneRenders.CommittedHashes[label])
            {
                failures.Add($"{label}, {backend.Simd.Describe()}: not the committed surface");
            }

            using var scalar = new SceneRenders([page.Name], 0);
            ManagedRasterBackend reference = scalar.CreateBackend();
            using RenderedImage expected = scalar.Draw(reference, page.Name, page.Dpi);
            if (SceneRenders.Difference(expected, reference, actual, backend) is { } difference)
            {
                failures.Add($"{label}: {difference}");
            }
        });

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Order(StringComparer.Ordinal)));
        string used = string.Join(", ", kernels.Keys);
        TestContext.WriteLine($"{pages.Length} surfaces, kernels: {used}");
        Assert.HasCount(1, kernels);
        if (SceneRenders.WhyUnsupported(width) is { } reason)
        {
            Assert.Inconclusive($"{pages.Length} surfaces are right with the kernels {used}, but {reason}.");
        }
    }
}
