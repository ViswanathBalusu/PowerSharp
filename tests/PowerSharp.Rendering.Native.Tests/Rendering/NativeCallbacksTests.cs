// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>
/// Calls the callbacks the way the core does, through their function pointers, with delegates that pass raw addresses, so no
/// unsafe code and no test stub in the library is needed. Struct offsets are those checked by StructLayoutTests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NativeCallbacksTests
{
    private const int PsOk = 0;
    private const int PsErrCallback = -8;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetImageDelegate(nint user, uint imageId, uint width, uint height, nint output);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReleaseImageDelegate(nint user, uint imageId, nint image);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetOutlineDelegate(nint user, uint outlineId, nint sink);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointDelegate(nint sink, float x, float y);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void QuadDelegate(nint sink, float x1, float y1, float x, float y);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CubicDelegate(nint sink, float x1, float y1, float x2, float y2, float x, float y);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CloseDelegate(nint sink);

    private static GetImageDelegate GetImage => Marshal.GetDelegateForFunctionPointer<GetImageDelegate>(NativeCallbacks.GetImagePointer);

    private static ReleaseImageDelegate ReleaseImage => Marshal.GetDelegateForFunctionPointer<ReleaseImageDelegate>(NativeCallbacks.ReleaseImagePointer);

    [TestMethod]
    [Requirement("FR-NAT-096")]
    public void GetImage_ThenRelease_PinsAndUnpinsTheMaterializedPixels()
    {
        var materializer = new FakeMaterializer();
        using var state = new RenderCallState(TestLists.ImageAndGlyphs(), materializer, default, CancellationToken.None);
        nint output = Marshal.AllocHGlobal(64);
        try
        {
            int status = GetImage(state.User, 0, 3, 2, output);

            Assert.AreEqual(PsOk, status);
            Assert.AreEqual(1, state.ActivePins);
            nint pixels = Marshal.ReadIntPtr(output, 0);
            Assert.AreEqual(3, Marshal.ReadInt32(output, IntPtr.Size));
            Assert.AreEqual(2, Marshal.ReadInt32(output, IntPtr.Size + 4));
            Assert.AreEqual(12, (int)Marshal.ReadIntPtr(output, IntPtr.Size + 8));
            Assert.AreEqual(0x5A, Marshal.ReadByte(pixels, 23));
            ReleaseImage(state.User, 0, output);
            Assert.AreEqual(0, state.ActivePins);
            Assert.IsTrue(materializer.Produced!.IsDisposed);
        }
        finally
        {
            Marshal.FreeHGlobal(output);
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-097")]
    public void GetImage_ThrowingMaterializer_ReturnsCallbackAndKeepsTheException()
    {
        var failure = new InvalidOperationException("decoder");
        using var state = new RenderCallState(TestLists.ImageAndGlyphs(), new FakeMaterializer { Failure = failure }, default, CancellationToken.None);

        int status = GetImage(state.User, 0, 3, 2, 0);

        Assert.AreEqual(PsErrCallback, status);
        Assert.AreSame(failure, state.Captured);
        Assert.AreEqual(0, state.ActivePins);
    }

    [TestMethod]
    [Requirement("FR-NAT-097")]
    public void GetImage_Cancelled_SetsTheFlagAndCapturesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        using var state = new RenderCallState(TestLists.ImageAndGlyphs(), new FakeMaterializer(), default, source.Token);
        Assert.AreEqual(0, Marshal.ReadInt32(state.CancelFlag));

        source.Cancel();
        int status = GetImage(state.User, 0, 3, 2, 0);

        Assert.AreEqual(1, Marshal.ReadInt32(state.CancelFlag));
        Assert.AreEqual(PsErrCallback, status);
        Assert.IsInstanceOfType<OperationCanceledException>(state.Captured);
        Assert.AreEqual(0, state.ActivePins);
    }

    [TestMethod]
    [Requirement("FR-NAT-096")]
    public void Dispose_PinNeverReleased_ReleasesAndCountsIt()
    {
        var materializer = new FakeMaterializer();
        var state = new RenderCallState(TestLists.ImageAndGlyphs(), materializer, default, CancellationToken.None);
        nint output = Marshal.AllocHGlobal(64);
        try
        {
            GetImage(state.User, 0, 1, 1, output);

            state.Dispose();

            Assert.AreEqual(1, state.LeakedPins);
            Assert.AreEqual(0, state.ActivePins);
            Assert.IsTrue(materializer.Produced!.IsDisposed);
        }
        finally
        {
            Marshal.FreeHGlobal(output);
        }
    }

    [TestMethod]
    [Requirement("FR-NAT-097")]
    public void GetGlyphOutline_SecondOutline_EmitsTheSecondDistinctGlyphThroughTheSink()
    {
        var emitted = new List<(string Verb, float X, float Y)>();
        PointDelegate move = (_, x, y) => emitted.Add(("M", x, y));
        PointDelegate line = (_, x, y) => emitted.Add(("L", x, y));
        QuadDelegate quad = (_, _, _, x, y) => emitted.Add(("Q", x, y));
        CubicDelegate cubic = (_, _, _, _, _, x, y) => emitted.Add(("C", x, y));
        CloseDelegate close = _ => emitted.Add(("Z", 0f, 0f));
        var sink = new PathSinkFunctions(
            Marshal.GetFunctionPointerForDelegate(move),
            Marshal.GetFunctionPointerForDelegate(line),
            Marshal.GetFunctionPointerForDelegate(quad),
            Marshal.GetFunctionPointerForDelegate(cubic),
            Marshal.GetFunctionPointerForDelegate(close));
        using var state = new RenderCallState(TestLists.ImageAndGlyphs(), new FakeMaterializer(), sink, CancellationToken.None);
        GetOutlineDelegate outline = Marshal.GetDelegateForFunctionPointer<GetOutlineDelegate>(NativeCallbacks.GetGlyphOutlinePointer);

        // Glyphs 1, 2, 1 have two distinct outlines: id 1 is glyph 2, id 2 does not exist.
        int status = outline(state.User, 1, 0);
        PowerSharp.Graphics.Paths.Path expected = BoxGlyphFontFace.Default.GetOutline(2);
        int missing = outline(state.User, 2, 0);

        Assert.AreEqual(PsOk, status);
        Assert.HasCount(expected.VerbCount, emitted);
        Assert.AreEqual(("M", expected.Points[0].X, expected.Points[0].Y), emitted[0]);
        Assert.AreEqual(PsErrCallback, missing);
        Assert.IsNotNull(state.Captured);
        GC.KeepAlive(move);
        GC.KeepAlive(line);
        GC.KeepAlive(quad);
        GC.KeepAlive(cubic);
        GC.KeepAlive(close);
    }

    [TestMethod]
    [Requirement("FR-NAT-096")]
    public void Surface_RowsAre64ByteAlignedAndTheAddressSurvivesACompactingCollection()
    {
        var pool = new PinnedSurfacePool();
        nint address;
        using (PinnedSurface surface = pool.Rent(17, 3))
        {
            address = surface.Address;
            surface.Pixels[0] = 7;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

            Assert.AreEqual(128, surface.Stride);
            Assert.AreEqual(0, (long)surface.Address % 64);
            Assert.AreEqual(address, surface.Address);
            Assert.AreEqual(7, Marshal.ReadByte(address));
            Assert.AreEqual(384, surface.Pixels.Length);
        }

        using PinnedSurface again = pool.Rent(17, 3);
        Assert.AreEqual(address, again.Address);
    }

    private sealed class FakeMaterializer : IImageMaterializer
    {
        public Exception? Failure { get; init; }

        public MaterializedImage? Produced { get; private set; }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsOptions().CreateReporter(), CancellationToken.None);
            RentedBuffer<byte> pixels = new BudgetedBufferPool(budget).Rent<byte>(targetPixelSize.Width * 4 * targetPixelSize.Height);
            pixels.Span.Fill(0x5A);
            return Produced = new MaterializedImage(pixels, targetPixelSize, targetPixelSize.Width * 4);
        }
    }
}
