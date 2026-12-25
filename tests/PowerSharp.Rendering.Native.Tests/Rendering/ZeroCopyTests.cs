// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>
/// T26.18.03: no pixels are copied between the binding and the core. The core draws into the pooled buffer of the binding and reads pictures from
/// the buffer of the materializer, and a page allocates next to nothing that is not kept for the next one. The core itself has its layers and
/// masks in memory of its own, which is not counted here (NFR-NAT-005).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NAT-006")]
public sealed class ZeroCopyTests
{
    private const byte Sentinel = 0x5A;
    private const int Width = 1200;
    private const int Height = 900;

    /// <summary>The largest amount of managed memory that a page may allocate, besides what the pools keep.</summary>
    private const long MaxBytesPerPage = 1024;

    [TestMethod]
    public void Draw_WritesIntoThePooledBufferOfTheSurface()
    {
        PsSurfaceDesc? seen = null;
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive()) { BeforePage = target => seen = target };
        var resources = new NativeRasterResources(api);
        using ResourceBudget budget = Budget();
        using var backend = new NativeRasterBackend(resources, RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer));
        DisplayList page = Page();

        // The buffer that the pool keeps after this is the one that the page is drawn into.
        nint pooled = 0;
        using (PinnedSurface kept = resources.Surfaces.Rent(Width, Height))
        {
            pooled = kept.Address;
        }

        using IRasterSurface surface = backend.RentSurface(Width, Height, budget);
        Fill(surface, Sentinel);
        Span<byte> row = surface.GetRow(Height / 2);
        Assert.AreEqual(pooled, ((NativeRasterSurface)surface).Describe().Address);

        backend.Draw(page, surface, new RasterDrawParameters { Budget = budget }, CancellationToken.None);

        Assert.AreEqual(PsStatus.Ok, api.Renders.Single().Status, api.Renders[0].Error);
        Assert.AreEqual(pooled, seen!.Value.Address);
        Assert.AreEqual((uint)Width, seen.Value.Width);
        // The page covers the left half with opaque red. The rest keeps the sentinel, so nothing wrote the whole buffer anew.
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, row[..4].ToArray());
        CollectionAssert.AreEqual(new byte[] { Sentinel, Sentinel, Sentinel, Sentinel }, row[((Width - 1) * 4)..].ToArray());
    }

    [TestMethod]
    public void GetImage_GivesTheAddressOfTheBufferOfTheMaterializer()
    {
        using ResourceBudget budget = Budget();
        var materializer = new GreenPictures(budget);
        DisplayList page = Page(withPicture: true);
        using var state = new RenderCallState(page, materializer, default, CancellationToken.None);
        nint image = Marshal.AllocHGlobal(Marshal.SizeOf<PsImageDesc>());
        try
        {
            int status = Marshal.GetDelegateForFunctionPointer<GetImageDelegate>(NativeCallbacks.GetImagePointer)(state.User, 0, 64, 64, image);

            Assert.AreEqual(0, status, state.Captured?.ToString());
            // The pixels are the first member of the description.
            Assert.AreEqual(materializer.LastAddress, Marshal.ReadIntPtr(image));
            Assert.AreEqual(1, materializer.Count);
        }
        finally
        {
            Marshal.FreeHGlobal(image);
        }
    }

    [TestMethod]
    public void Draw_WithAPicture_ReadsItFromTheBufferOfTheMaterializer()
    {
        NativeRasterBackend engine = Engine(out ResourceBudget budget, out GreenPictures materializer);
        using (budget)
        using (engine)
        using (IRasterSurface surface = engine.RentSurface(Width, Height, budget))
        {
            engine.Draw(Page(withPicture: true), surface, new RasterDrawParameters { Budget = budget }, CancellationToken.None);

            Assert.IsGreaterThanOrEqualTo(1, materializer.Count);
            CollectionAssert.AreEqual(new byte[] { 0, 255, 0, 255 }, surface.GetRow(Height / 2).Slice(Width * 3, 4).ToArray());
        }
    }

    [TestMethod]
    public void Draw_AfterTheFirstPage_AllocatesLessThanAKilobyte()
    {
        NativeRasterBackend engine = Engine(out ResourceBudget budget, out _);
        using (budget)
        using (engine)
        using (IRasterSurface surface = engine.RentSurface(Width, Height, budget))
        {
            DisplayList page = Page();
            var parameters = new RasterDrawParameters { Budget = budget };
            for (int i = 0; i < 50; i++)
            {
                engine.Draw(page, surface, parameters, CancellationToken.None);
            }

            const int Pages = 20;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < Pages; i++)
            {
                engine.Draw(page, surface, parameters, CancellationToken.None);
            }

            long perPage = (GC.GetAllocatedBytesForCurrentThread() - before) / Pages;

            // A buffer for the pixels would have 4.3 MB.
            Assert.IsLessThan(MaxBytesPerPage, perPage);
        }
    }

    private delegate int GetImageDelegate(nint user, uint imageId, uint width, uint height, nint output);

    private static NativeRasterBackend Engine(out ResourceBudget budget, out GreenPictures materializer)
    {
        INativeRenderApi api = NativeBuild.ApiOrInconclusive();
        budget = Budget();
        materializer = new GreenPictures(budget);
        return new NativeRasterBackend(new NativeRasterResources(api), new RasterBackendOptions { ImageMaterializer = materializer }, new NativeBackendOptions(NativeMode.Prefer));
    }

    private static ResourceBudget Budget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
    }

    private static void Fill(IRasterSurface surface, byte value)
    {
        for (int y = 0; y < surface.Height; y++)
        {
            surface.GetRow(y).Fill(value);
        }
    }

    // Opaque red over the left half, and a picture over the right one.
    private static DisplayList Page(bool withPicture = false)
    {
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        const float Half = Width / 2f;
        builder.FillPath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(Half, 0f)).LineTo(new Vector2(Half, Height)).LineTo(new Vector2(0f, Height)).Close().ToPath()),
            builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))),
            FillRule.NonZero);
        if (withPicture)
        {
            ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute([1]), ImageFormat.Png, new Size2I(64, 64), 96f, 96f));
            builder.DrawImage(image, Matrix3x2.CreateScale(Half, Height) * Matrix3x2.CreateTranslation(Half, 0f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Nearest, 1f);
        }

        return builder.Build();
    }

    /// <summary>Gives green pictures and remembers where the pixels of the last one are.</summary>
    private sealed class GreenPictures(ResourceBudget budget) : IImageMaterializer
    {
        public nint LastAddress { get; private set; }

        public int Count { get; private set; }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            RentedBuffer<byte> pixels = budget.Buffers.Rent<byte>(64 * 64 * 4);
            MemoryMarshal.Cast<byte, uint>(pixels.Span).Fill(0xFF00FF00);
            LastAddress = Marshal.UnsafeAddrOfPinnedArrayElement(MemoryMarshal.TryGetArray(pixels.Memory, out ArraySegment<byte> segment) ? segment.Array! : throw new InvalidOperationException(), segment.Offset);
            Count++;
            return new MaterializedImage(pixels, new Size2I(64, 64), 64 * 4);
        }
    }
}
