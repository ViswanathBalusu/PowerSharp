// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Building;

/// <summary>Builders that one page after the other uses, and hints of the size of a page (T03.11.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DLS-001")]
public sealed class BuilderPoolTests
{
    private static readonly SizeF s_size = new(960, 540);

    [TestMethod]
    public void AReusedBuilder_BuildsWhatANewOneDoes()
    {
        var pool = new BuilderPool(1);
        byte[] expected = Encode(TypicalSlideScene.Build());
        DisplayListBuilder? first = null;

        for (int page = 0; page < 3; page++)
        {
            DisplayListBuilder builder = pool.Rent(TypicalSlideScene.PageSize, TypicalSlideScene.Info, new ColorF(1, 1, 1, 1));
            Assert.AreSame(first ??= builder, builder);
            TypicalSlideScene.Generate(builder);
            DisplayList list = builder.Build();
            pool.Return(builder);

            // The next page must not change a finished one.
            DisplayListBuilder other = pool.Rent(s_size);
            Assert.AreSame(first, other);
            Draw(other, 5);
            _ = other.Build();
            pool.Return(other);

            CollectionAssert.AreEqual(expected, Encode(list));
        }
    }

    [TestMethod]
    public void ARentedBuilder_HasNothingOfThePageBefore()
    {
        var pool = new BuilderPool(1);
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        DisplayListBuilder builder = pool.Rent(s_size, TypicalSlideScene.Info, new ColorF(1, 0, 0, 1), reporter, ResourceLimits.Server with { MaxDisplayListCommands = 3 }, commandBudget: 2);
        Draw(builder, 5);
        Assert.IsTrue(builder.IsCommandBudgetSpent);
        _ = builder.Build();

        // Added after the last page and never drawn.
        _ = builder.AddPath(Segment(77));
        pool.Return(builder);
        Assert.IsNull(builder.Diagnostics);

        DisplayListBuilder next = pool.Rent(new SizeF(100, 50));

        Assert.AreSame(builder, next);
        Assert.AreEqual((new SizeF(100, 50), default(PageInfo), null, null), (next.PageSize, next.Info, next.Diagnostics, next.CommandBudget));
        Assert.IsNull(next.Background);
        Assert.IsFalse(next.IsCommandBudgetSpent);
        Draw(next, 5);
        DisplayList list = next.Build();
        Assert.AreEqual(5, list.CommandCount);
        Assert.AreEqual(5, list.Resources.PathCount);
        Assert.AreEqual(0, list.DroppedCommandCount);
    }

    [TestMethod]
    public void AReturnedBuilder_RecordsNothing()
    {
        var pool = new BuilderPool(1);
        DisplayListBuilder builder = pool.Rent(s_size);
        pool.Return(builder);

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.PushTransform(Matrix3x2.Identity));
        Assert.ThrowsExactly<InvalidOperationException>(builder.BeginSubList);
        Assert.ThrowsExactly<InvalidOperationException>(builder.Build);
        Assert.ThrowsExactly<ArgumentException>(() => pool.Return(builder));
    }

    [TestMethod]
    public void AnUnfinishedBuilder_IsNotTaken()
    {
        var pool = new BuilderPool(1);
        DisplayListBuilder builder = pool.Rent(s_size);
        builder.PushTransform(Matrix3x2.Identity);
        Assert.ThrowsExactly<ArgumentException>(() => pool.Return(builder));
        builder.PopTransform();
        Assert.ThrowsExactly<ArgumentException>(() => pool.Return(builder));
        Assert.ThrowsExactly<ArgumentException>(() => pool.Return(builder.BeginSubList()));

        _ = builder.Build();
        pool.Return(builder);
        Assert.AreSame(builder, pool.Rent(s_size));
    }

    /// <summary>A sub-list of a page that was built cannot get into the next page of the same builder.</summary>
    [TestMethod]
    public void ALateSubList_DoesNotReachTheNextPage()
    {
        var pool = new BuilderPool(1);
        DisplayListBuilder builder = pool.Rent(s_size);
        DisplayListBuilder late = builder.BeginSubList();
        _ = builder.Build();
        pool.Return(builder);
        builder = pool.Rent(s_size);
        Draw(builder, 2);

        Draw(late, 7);

        Assert.ThrowsExactly<InvalidOperationException>(() => late.EndSubList());
        DisplayList list = builder.Build();
        Assert.AreEqual((2, 2, 0), (list.CommandCount, list.Resources.PathCount, list.Resources.SubListCount));
    }

    [TestMethod]
    public void AWrongPage_IsRefused_AndLeavesTheBuilder()
    {
        var pool = new BuilderPool(1);
        DisplayListBuilder builder = pool.Rent(s_size);
        pool.Return(builder);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pool.Rent(new SizeF(-1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pool.Rent(s_size, background: new ColorF(float.NaN, 0, 0, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pool.Rent(s_size, commandBudget: -1));

        Assert.AreSame(builder, pool.Rent(s_size));
    }

    [TestMethod]
    public void ManyThreads_NeverShareABuilder()
    {
        var pool = new BuilderPool(2);
        Parallel.For(0, 200, new ParallelOptions { MaxDegreeOfParallelism = 8 }, index =>
        {
            DisplayListBuilder builder = pool.Rent(s_size);
            Draw(builder, 1 + (index % 50));
            DisplayList list = builder.Build();
            pool.Return(builder);
            Assert.AreEqual(1 + (index % 50), list.CommandCount);
            Assert.AreEqual(1 + (index % 50), list.Resources.PathCount);
        });
    }

    /// <summary>A hint changes nothing in the list, whether it is too small, too large or without sense.</summary>
    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(40, 40)]
    [DataRow(int.MaxValue, int.MaxValue)]
    [DataRow(-5, 0)]
    public void AHint_ChangesNoResult(int commands, int resources)
    {
        var plain = new DisplayListBuilder(s_size);
        Draw(plain, 40);
        var builder = new DisplayListBuilder(s_size);
        Draw(builder, 3);

        // In the middle too: what is recorded stays.
        builder.EnsureCapacity(commands, resources);
        Draw(builder, 40, from: 3);

        CollectionAssert.AreEqual(Encode(plain.Build()), Encode(builder.Build()));
    }

    /// <summary>What a page keeps is its list. The rest comes from the pools: the third page of a builder takes little more than the arrays of the list.</summary>
    [TestMethod]
    [DoNotParallelize]
    public void AReusedBuilder_AllocatesLittleMoreThanTheList()
    {
        const int Commands = 1000;
        var pool = new BuilderPool(1);
        Path[] paths = [.. Enumerable.Range(0, Commands).Select(Segment)];
        long least = long.MaxValue;
        for (int page = 0; page < 6; page++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            DisplayListBuilder builder = pool.Rent(s_size);
            PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1)));
            foreach (Path path in paths)
            {
                builder.FillPath(builder.AddPath(path), paint);
            }

            _ = builder.Build();
            pool.Return(builder);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // A command, its bounds and a reference to its path.
        long list = Commands * (System.Runtime.CompilerServices.Unsafe.SizeOf<PowerSharp.Graphics.Commands.Command>() + 16 + 8);
        Assert.IsLessThan(list + 4096, least);
    }

    private static byte[] Encode(DisplayList list)
    {
        var output = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(list, output);
        return output.WrittenSpan.ToArray();
    }

    private static void Draw(DisplayListBuilder builder, int count, int from = 0)
    {
        PaintId paint = builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 1)));
        for (int i = from; i < count; i++)
        {
            builder.FillPath(builder.AddPath(Segment(i)), paint);
        }
    }

    private static Path Segment(int index)
    {
        return new PathBuilder().MoveTo(new Vector2(index, 0)).LineTo(new Vector2(index + 10, 20)).LineTo(new Vector2(index, 20)).Close().ToPath();
    }
}
