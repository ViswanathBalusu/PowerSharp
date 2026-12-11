// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

/// <summary>Tests of <see cref="MaterializedImage"/> (T03.06.03, FR-DLS-053): validation, pixel access and the return of the pooled buffer.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-053")]
public sealed class MaterializedImageTests
{
    private static ResourceBudget CreateBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    [TestMethod]
    public void Constructor_HoldsSizeStrideAndPixels()
    {
        using ResourceBudget budget = CreateBudget();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(2 * 12);
        buffer.Span.Fill(7);

        var image = new MaterializedImage(buffer, new Size2I(2, 2), 12);

        Assert.AreEqual(new Size2I(2, 2), image.Size);
        Assert.AreEqual(12, image.Stride);
        Assert.AreEqual(24L, image.ByteCount);
        Assert.AreEqual(24, image.Pixels.Length);
        Assert.AreEqual(24, image.Memory.Length);
        Assert.IsTrue(image.Pixels.SequenceEqual(buffer.Span[..24]));
        Assert.IsFalse(image.IsDisposed);
        Assert.AreEqual("MaterializedImage 2 x 2, stride 12", image.ToString());
        image.Dispose();
    }

    [TestMethod]
    public void Pixels_ExposeOnlyStrideTimesHeightBytes_EvenWhenTheBufferIsLonger()
    {
        using ResourceBudget budget = CreateBudget();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(100);

        using var image = new MaterializedImage(buffer, new Size2I(4, 4), 16);

        Assert.AreEqual(64, image.Pixels.Length);
        Assert.AreEqual(64, image.Memory.Length);
    }

    [TestMethod]
    public void Dispose_ReturnsTheBufferOnce_AndPixelsThrowAfterwards()
    {
        using ResourceBudget budget = CreateBudget();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64);
        var image = new MaterializedImage(buffer, new Size2I(4, 4), 16);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        image.Dispose();
        image.Dispose();

        Assert.IsTrue(image.IsDisposed);
        Assert.IsTrue(buffer.IsReturned);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = image.Pixels.Length);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = image.Memory.Length);
        Assert.AreEqual(new Size2I(4, 4), image.Size);
        Assert.AreEqual(16, image.Stride);
        StringAssert.EndsWith(image.ToString(), ", disposed");
    }

    [TestMethod]
    public void Constructor_RejectsWhatCannotBeAnImage_AndLeavesTheBufferWithTheCaller()
    {
        using ResourceBudget budget = CreateBudget();
        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64);

        Assert.ThrowsExactly<ArgumentNullException>(() => new MaterializedImage(null!, new Size2I(4, 4), 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(0, 4), 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(4, -1), 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(4, 4), 15));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(4, 5), 16));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(8, 4), 32));
        Assert.IsFalse(buffer.IsReturned);
    }

    [TestMethod]
    public void Constructor_RejectsAReturnedBuffer()
    {
        using ResourceBudget budget = CreateBudget();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64);
        buffer.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => new MaterializedImage(buffer, new Size2I(4, 4), 16));
    }

    [TestMethod]
    public void Constructor_HugeStrideTimesHeight_DoesNotOverflow()
    {
        using ResourceBudget budget = CreateBudget();
        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializedImage(buffer, new Size2I(int.MaxValue / 4, 4), int.MaxValue));
    }
}
