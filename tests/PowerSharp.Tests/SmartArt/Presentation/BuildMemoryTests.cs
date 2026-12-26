// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The memory of a build grows with the nodes, not with their square (NFR-SMA-002, NFR-SMA-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-007")]
public sealed class BuildMemoryTests
{
    public static IEnumerable<SmartArtLayout> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => info.Layout);

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void FourTimesTheNodes_AllocateAboutFourTimesTheMemory(SmartArtLayout layout)
    {
        long few = Allocated(layout, 100);
        long many = Allocated(layout, 400);

        // Lists that double leave a part unused; a square would be sixteen times.
        Assert.IsLessThan(6 * few, many);
    }

    private static long Allocated(SmartArtLayout layout, int count)
    {
        using var presentation = Presentation.Create();
        SmartArtDiagram diagram = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.Zero, Length.Zero, Length.FromCentimeters(20), Length.FromCentimeters(12)),
            layout,
            new SmartArtCreateOptions { Nodes = [.. Enumerable.Range(0, count).Select(static i => new SmartArtNodeSpec("Node " + i.ToString(CultureInfo.InvariantCulture)))] }).Diagram;
        LayoutDefinition definition = diagram.Definitions!.Layout!;

        // The first build fills the caches of the model and of the runtime.
        _ = PresentationTreeBuilder.Build(diagram.Data, definition, ResourceLimits.Server);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = PresentationTreeBuilder.Build(diagram.Data, definition, ResourceLimits.Server);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
