// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Output;

// Premultiplied pixels in an array.
internal sealed class ArraySurface(int width, int height) : IRasterSurface
{
    internal byte[] Bytes { get; } = new byte[width * height * 4];

    internal bool IsDisposed { get; private set; }

    public int Width => width;

    public int Height => height;

    public Span<byte> GetRow(int y)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return Bytes.AsSpan(y * width * 4, width * 4);
    }

    public void Dispose()
    {
        IsDisposed = true;
    }

    internal static ArraySurface Of(int width, params byte[] rgba)
    {
        var surface = new ArraySurface(width, rgba.Length / 4 / width);
        rgba.CopyTo(surface.Bytes, 0);
        return surface;
    }
}

// An engine that draws nothing, or what a test tells it to, and records its calls.
internal sealed class FakeEngine(Action<IRasterSurface>? draw = null) : IRasterEngine
{
    internal List<string> Calls { get; } = [];

    internal List<ArraySurface> Surfaces { get; } = [];

    internal RasterDrawParameters? Parameters { get; private set; }

    public RasterBackendKind Kind => RasterBackendKind.Native;

    public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
    {
        Calls.Add(FormattableString.Invariant($"rent {width}x{height}"));
        var surface = new ArraySurface(width, height);
        Surfaces.Add(surface);
        return surface;
    }

    public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
    {
        Calls.Add("draw");
        Parameters = parameters;
        draw?.Invoke(target);
    }

    public RasterIsland Render(IslandRequest request, CancellationToken ct)
    {
        throw new NotSupportedException();
    }

    public void Dispose()
    {
        Calls.Add("dispose");
    }
}

internal static class OutputPages
{
    // A page of boxes in points over an optional background.
    internal static DisplayList Page(float width, float height, ColorF? background, params (RectangleF Box, ColorF Color)[] boxes)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height), background: background);
        foreach ((RectangleF box, ColorF color) in boxes)
        {
            var path = new PathBuilder()
                .MoveTo(new Vector2(box.X, box.Y))
                .LineTo(new Vector2(box.X + box.Width, box.Y))
                .LineTo(new Vector2(box.X + box.Width, box.Y + box.Height))
                .LineTo(new Vector2(box.X, box.Y + box.Height))
                .Close()
                .ToPath();
            builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
        }

        return builder.Build();
    }

    internal static RasterImage Gray(int width, int height, Func<int, int, byte> value)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Gray8);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                row[x] = value(x, y);
            }
        }

        return image;
    }

    internal static byte[] Bytes(RasterImage image)
    {
        var bytes = new List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            bytes.AddRange(image.GetRowSpan(y));
        }

        return [.. bytes];
    }
}
