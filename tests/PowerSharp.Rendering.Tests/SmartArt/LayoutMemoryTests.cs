// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>What the layout engine allocates grows with the diagram and not faster (T18.29.04, the first part of NFR-SMA-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-007")]
public sealed class LayoutMemoryTests
{
    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    [Timeout(TestTimeouts.Slow)]
    public void FourTimesTheNodes_AllocateAboutFourTimesTheMemory(SmartArtLayout layout)
    {
        long few = Allocated(layout, 50);
        long many = Allocated(layout, 200);

        TestContext.WriteLine($"{layout}: {few} bytes for 50 nodes, {many} for 200");

        // The search for a scale takes a few more or fewer steps; a square would be sixteen times.
        Assert.IsLessThan(6 * few, many);
    }

    private static long Allocated(SmartArtLayout layout, int count)
    {
        using var deck = new FitTestDeck();
        SmartArtNodeSpec[] nodes = [.. Enumerable.Range(0, count).Select(static i => new SmartArtNodeSpec("Node " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)))];
        SmartArtFrame frame = deck.Slide.Shapes.Shapes.AddSmartArt(FitTestDeck.Bounds(10, 10, 900, 500), layout, new SmartArtCreateOptions { Nodes = nodes });
        var service = new SmartArtLayoutService(deck.Fonts);

        // The first layout fills the caches of the fonts and of the runtime.
        _ = service.Layout(frame, new SmartArtLayoutRequest(), CancellationToken.None);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = service.Layout(frame, new SmartArtLayoutRequest(), CancellationToken.None);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
