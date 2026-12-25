// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>The addresses of the five <c>path_sink_*</c> functions of the table.</summary>
internal readonly record struct PathSinkFunctions(nint MoveTo, nint LineTo, nint QuadTo, nint CubicTo, nint Close);

/// <summary>
/// What the callbacks of one render call work on: the images, the glyph outlines, the pins that are out, the cancel flag and
/// the first exception a callback caught. The core reaches it through the handle in <c>PsCallbacks.user</c>. Callbacks run
/// only on the calling thread (FR-NAT-029), so the state is not synchronized.
/// </summary>
internal sealed class RenderCallState : IDisposable
{
    private readonly DisplayList _list;
    private readonly IImageMaterializer _materializer;
    private readonly PathSinkFunctions _sink;

    // On the pinned object heap, so the core may read it for the whole call.
    private readonly int[] _cancel = GC.AllocateArray<int>(1, pinned: true);
    private readonly CancellationTokenRegistration _registration;

    // Made for the pages that need them, so that the others allocate less.
    private ImageHandleTable? _images;
    private List<Pin>? _pins;
    private List<Path>? _outlines;
    private GCHandle _self;

    internal RenderCallState(DisplayList list, IImageMaterializer materializer, PathSinkFunctions sink, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(materializer);
        _list = list;
        _materializer = materializer;
        _sink = sink;
        Token = cancellationToken;
        _self = GCHandle.Alloc(this);
        _registration = cancellationToken.UnsafeRegister(static state => Volatile.Write(ref ((int[])state!)[0], 1), _cancel);
    }

    internal CancellationToken Token { get; }

    /// <summary>The value of <c>PsCallbacks.user</c>.</summary>
    internal nint User => GCHandle.ToIntPtr(_self);

    /// <summary>The address of <c>PsCallbacks.cancel_flag</c>.</summary>
    internal nint CancelFlag => Marshal.UnsafeAddrOfPinnedArrayElement(_cancel, 0);

    /// <summary>The first exception a callback caught, to be rethrown after the call (FR-NAT-094).</summary>
    internal Exception? Captured { get; private set; }

    /// <summary>Whether a picture could not be decoded. The managed rasterizer draws a placeholder for it and reports it.</summary>
    internal bool HasImageFailure { get; private set; }

    /// <summary>The <c>PS_DEGRADED_*</c> bits of the finished call.</summary>
    internal uint DegradedFlags { get; set; }

    /// <summary>The buffers that are pinned and not yet released.</summary>
    internal int ActivePins => _pins?.Count ?? 0;

    /// <summary>The pins that the core did not release and <see cref="Dispose"/> had to.</summary>
    internal int LeakedPins { get; private set; }

    internal static RenderCallState FromUser(nint user)
    {
        return (RenderCallState)GCHandle.FromIntPtr(user).Target!;
    }

    internal void Capture(Exception exception)
    {
        Captured ??= exception;
    }

    /// <summary>Materializes the image and keeps it pinned until <see cref="ReleaseImage"/>.</summary>
    // SAFETY: the returned pointer is the pinned start of a buffer of stride * height bytes that stays pinned until released.
    internal unsafe PsImageDesc GetImage(uint imageId, uint targetWidth, uint targetHeight)
    {
        Token.ThrowIfCancellationRequested();
        _images ??= ImageHandleTable.Create(_list);
        if (!_images.TryGetImage(imageId, out ImageResource? resource))
        {
            throw new InvalidOperationException("The core asked for an image that the display list does not have.");
        }

        var size = new Size2I(checked((int)targetWidth), checked((int)targetHeight));
        MaterializedImage image;
        try
        {
            image = _materializer.Materialize(resource, size, Token);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or DiagnosticAbortedException or OutOfMemoryException))
        {
            HasImageFailure = true;
            throw;
        }

        MemoryHandle pin = image.Memory.Pin();
        (_pins ??= []).Add(new Pin(imageId, (nint)pin.Pointer, image, pin));
        return new PsImageDesc
        {
            Pixels = (byte*)pin.Pointer,
            Width = (uint)image.Size.Width,
            Height = (uint)image.Size.Height,
            Stride = (nuint)image.Stride,
            Format = PinnedSurfacePool.FormatRgba8Premultiplied,
        };
    }

    internal void ReleaseImage(uint imageId, nint pixels)
    {
        for (int i = ActivePins - 1; i >= 0; i--)
        {
            if (_pins![i].ImageId == imageId && _pins[i].Pixels == pixels)
            {
                _pins[i].Release();
                _pins.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>Writes the outline with the given <c>GLYPH_OUTLINES</c> index into the sink, in em units.</summary>
    // SAFETY: the sink functions are those of the loaded table and the sink pointer is passed back unchanged.
    internal unsafe void EmitGlyphOutline(uint outlineId, PsPathSink* sink)
    {
        _outlines ??= CollectOutlines(_list);
        Path path = _outlines[checked((int)outlineId)];
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    ((delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void>)_sink.MoveTo)(sink, points[next].X, points[next].Y);
                    next++;
                    break;
                case PathVerb.LineTo:
                    ((delegate* unmanaged[Cdecl]<PsPathSink*, float, float, void>)_sink.LineTo)(sink, points[next].X, points[next].Y);
                    next++;
                    break;
                case PathVerb.QuadTo:
                    ((delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, void>)_sink.QuadTo)(
                        sink, points[next].X, points[next].Y, points[next + 1].X, points[next + 1].Y);
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    ((delegate* unmanaged[Cdecl]<PsPathSink*, float, float, float, float, float, float, void>)_sink.CubicTo)(
                        sink, points[next].X, points[next].Y, points[next + 1].X, points[next + 1].Y, points[next + 2].X, points[next + 2].Y);
                    next += 3;
                    break;
                default:
                    ((delegate* unmanaged[Cdecl]<PsPathSink*, void>)_sink.Close)(sink);
                    break;
            }
        }
    }

    public void Dispose()
    {
        if (!_self.IsAllocated)
        {
            return;
        }

        // Disposing the registration waits for a running cancellation callback.
        _registration.Dispose();
        LeakedPins = ActivePins;
        if (_pins is not null)
        {
            foreach (Pin pin in _pins)
            {
                pin.Release();
            }

            _pins.Clear();
        }

        _self.Free();
    }

    /// <summary>
    /// The outlines in the numbering of the encoder (docs/formats/psdl.md section 5.8): one per distinct face, glyph and
    /// synthetic bold width, in order of first use over the glyph runs. Faces cache the outlines they read.
    /// </summary>
    private static List<Path> CollectOutlines(DisplayList list)
    {
        var outlines = new List<Path>();
        var seen = new HashSet<(FontFaceIdentity Face, uint Glyph, uint Bold)>();
        foreach (object resource in list.Resources.GlyphRuns.AsSpan())
        {
            var run = (GlyphRun)resource;
            float bold = run.SyntheticStyle.BoldWidth;
            foreach (uint glyph in run.GlyphIds)
            {
                if (seen.Add((run.Face.Identity, glyph, BitConverter.SingleToUInt32Bits(bold))))
                {
                    outlines.Add(SyntheticStyle.EmboldenOutline(run.Face.GetOutline(glyph), bold));
                }
            }
        }

        return outlines;
    }

    private readonly record struct Pin(uint ImageId, nint Pixels, MaterializedImage Image, MemoryHandle Handle)
    {
        public void Release()
        {
            Handle.Dispose();
            Image.Dispose();
        }
    }
}
