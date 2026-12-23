// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Tests.Raster.Parity;

/// <summary>A second managed engine with a planted error, in the place of a native one: a harness must be able to fail.</summary>
internal sealed class ChangedEngine : IRasterBackendFactory
{
    /// <summary>Gets what changes the page before it is drawn.</summary>
    public Func<DisplayList, DisplayList> Page { get; init; } = static page => page;

    /// <summary>Gets what changes how the page is drawn.</summary>
    public Func<RasterDrawParameters, RasterDrawParameters> Parameters { get; init; } = static parameters => parameters;

    /// <summary>Gets what changes the pixels: called for each byte with its column in bytes, its row and its value.</summary>
    public Func<int, int, byte, byte>? Pixels { get; init; }

    public RasterBackendKind Kind => RasterBackendKind.Native;

    public bool IsAvailable => true;

    public bool IsEnabledForCurrentPlatform => true;

    public string? UnavailableReason => null;

    /// <summary>Fills every path of a list with the other fill rule.</summary>
    public static DisplayList SwapFillRules(DisplayList page)
    {
        Command[] commands = page.Commands.ToArray();
        for (int i = 0; i < commands.Length; i++)
        {
            if (commands[i].Opcode == Opcode.FillPath)
            {
                // The second byte of the 16 holds the fill rule (see the remarks of Command).
                MemoryMarshal.AsBytes(commands.AsSpan(i, 1))[1] = (byte)(commands[i].AsFillPath().FillRule == FillRule.NonZero ? FillRule.EvenOdd : FillRule.NonZero);
            }
        }

        return DisplayListSlice.With(page, commands);
    }

    public IRasterEngine CreateEngine(RasterBackendOptions options)
    {
        return new Engine(new ManagedRasterEngine(options), this);
    }

    private sealed class Engine(ManagedRasterEngine inner, ChangedEngine changes) : IRasterEngine
    {
        public RasterBackendKind Kind => RasterBackendKind.Native;

        public IRasterSurface RentSurface(int width, int height, ResourceBudget budget)
        {
            return inner.RentSurface(width, height, budget);
        }

        public void Draw(DisplayList page, IRasterSurface target, RasterDrawParameters parameters, CancellationToken ct)
        {
            inner.Draw(changes.Page(page), target, changes.Parameters(parameters), ct);
            for (int y = 0; changes.Pixels is not null && y < target.Height; y++)
            {
                Span<byte> row = target.GetRow(y);
                for (int x = 0; x < target.Width * 4; x++)
                {
                    row[x] = changes.Pixels(x, y, row[x]);
                }
            }
        }

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            DisplayList page = changes.Page(request.Page);
            return ((IRasterIslandRenderer)inner).Render(ReferenceEquals(page, request.Page) ? request : IslandRequest.ForPage(page, request.Bounds, request.Dpi), ct);
        }

        public void Dispose()
        {
            inner.Dispose();
        }
    }
}
