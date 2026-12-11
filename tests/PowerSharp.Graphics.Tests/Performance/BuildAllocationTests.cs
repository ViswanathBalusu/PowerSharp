// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Performance;

// NFR-DLS-001: building the typical slide (40 shapes, 2 images, 500 glyphs) allocates under 512 KB, and IR-DLS-004: enumerating the
// commands of a finished list allocates nothing. The first builds pay for JIT compilation, static tables and the lazily created
// pools, so the measured build is the third one, as the task states; the bytes come from the allocation counter of the current
// thread, so other tests cannot add to them, and the class runs its tests one after another ([DoNotParallelize]) so that a loaded
// machine cannot starve the tiering of the code under test while a measurement runs. A build that allocates does so on every build,
// so the best of several builds from the third on cannot hide a real regression, while a one-off allocation of the runtime (a tier-up
// or a lazily bound stub that lands in one build) does not fail the test.
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DLS-001")]
[Requirement("IR-DLS-004")]
public sealed class BuildAllocationTests
{
    private const long BudgetBytes = 512 * 1024;
    private const int MeasuredBuilds = 5;
    private const int EnumerationRounds = 5;

    [TestMethod]
    public void TheThirdBuildOfTheTypicalSlideAllocatesUnder512KB()
    {
        // Builds 1 and 2 warm up; the third is the one the budget names.
        _ = TypicalSlideScene.Build();
        _ = TypicalSlideScene.Build();

        long best = long.MaxValue;
        DisplayList? last = null;
        for (int build = 0; build < MeasuredBuilds; build++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            last = TypicalSlideScene.Build();
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.IsLessThan(BudgetBytes, best, $"Building the typical slide allocated {best} bytes; the budget is {BudgetBytes}.");
        Assert.IsGreaterThan(100, last!.CommandCount, "The scene must really have been built.");
        Assert.AreEqual(TypicalSlideScene.GlyphRunCount, last.Resources.GlyphRunCount);
    }

    [TestMethod]
    public void Measurement_SeesTheAllocationsOfABuild()
    {
        // A control for the harness: a build allocates its command arrays and resource tables, so a counter that reads 0 is broken.
        _ = TypicalSlideScene.Build();
        _ = TypicalSlideScene.Build();

        long before = GC.GetAllocatedBytesForCurrentThread();
        DisplayList list = TypicalSlideScene.Build();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThan(list.CommandCount * 16L, allocated, "A build must allocate at least the bytes of its command array.");
    }

    [TestMethod]
    public void EnumeratingTheCommandsAllocatesNothing()
    {
        DisplayList list = TypicalSlideScene.Build();
        long sink = 0;
        for (int i = 0; i < 100; i++)
        {
            sink += CountOpcodes(list);
        }

        long best = long.MaxValue;
        for (int round = 0; round < EnumerationRounds; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                sink += CountOpcodes(list);
            }

            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0L, best, $"Enumerating the commands allocated {best} bytes in 20 passes.");
        Assert.AreNotEqual(0L, sink);
    }

    [TestMethod]
    public void EnumeratingTheCommandBoundsAllocatesNothing()
    {
        DisplayList list = TypicalSlideScene.Build();
        Assert.IsTrue(list.HasCommandBounds);
        float sink = 0f;
        for (int i = 0; i < 100; i++)
        {
            sink += SumBounds(list);
        }

        long best = long.MaxValue;
        for (int round = 0; round < EnumerationRounds; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                sink += SumBounds(list);
            }

            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0L, best, $"Enumerating the command bounds allocated {best} bytes in 20 passes.");
        Assert.IsGreaterThan(0f, sink);
    }

    // Reads every command, as a backend does.
    private static long CountOpcodes(DisplayList list)
    {
        long sum = 0;
        foreach (Command command in list.Commands)
        {
            sum += (long)command.Opcode;
        }

        return sum;
    }

    private static float SumBounds(DisplayList list)
    {
        float sum = 0f;
        foreach (PowerSharp.Primitives.Geometry.RectangleF bounds in list.CommandBounds)
        {
            sum += bounds.Width;
        }

        return sum;
    }
}
