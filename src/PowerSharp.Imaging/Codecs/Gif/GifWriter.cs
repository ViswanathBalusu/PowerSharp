// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Gif;

namespace PowerSharp.Imaging;

/// <summary>
/// Writes an animated GIF frame by frame (spec 14 section 3.5, FR-IMG-196, FR-IMG-301): the first frame gives the global colour table;
/// a frame with other colours gets a local one. A frame after the first holds only the rectangle that it changes, with the unchanged pixels
/// transparent (FR-IMG-302), so the canvas is kept in memory; the stream need not seek.
/// </summary>
/// <remarks>Call <see cref="Complete"/> to write the trailer; disposing without it leaves the file unfinished. The stream is not closed.</remarks>
public sealed class GifWriter : IDisposable
{
    // An animation on a larger canvas has its frames written whole, because the comparison keeps four bytes for each pixel.
    private const long MaximumDifferPixels = 1L << 28;

    private readonly Stream _output;
    private readonly PixelSize _canvas;
    private readonly GifEncoderOptions _options;
    private byte[]? _globalTable;
    private Dictionary<uint, byte>? _globalColors;
    private int _globalTransparent = -1;
    private GifFrameDiffer? _differ;
    private bool _completed;
    private bool _disposed;

    /// <summary>Initializes a writer.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="canvas">The size of the logical screen, each side from 1 to 65,535.</param>
    /// <param name="options">The options of the palette and the loop count.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The canvas is empty or too large.</exception>
    public GifWriter(Stream output, PixelSize canvas, GifEncoderOptions options)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        if (canvas.Width is < 1 or > ushort.MaxValue || canvas.Height is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(canvas), canvas, "Each side of the canvas is from 1 to 65,535 pixels.");
        }

        _output = output;
        _canvas = canvas;
        _options = options;
    }

    /// <summary>Writes a frame.</summary>
    /// <param name="frame">The pixels; they must lie within the canvas.</param>
    /// <param name="delay">How long the frame is shown, rounded to centiseconds and at most 655.35 s.</param>
    /// <param name="disposal">What happens to the area of the frame before the next one.</param>
    /// <param name="offset">Where the top-left pixel of the frame goes on the canvas.</param>
    /// <param name="cancellationToken">The token that cancels the write; the file is unusable after a cancellation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The delay, disposal or offset is out of range, or the frame sticks out of the canvas.</exception>
    /// <exception cref="InvalidOperationException">The writer was completed.</exception>
    public void AddFrame(RasterImage frame, TimeSpan delay, GifDisposal disposal = GifDisposal.None, PixelPoint offset = default, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ObjectDisposedException.ThrowIf(frame.IsDisposed, frame);
        RequireOpen();
        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        if (!Enum.IsDefined(disposal))
        {
            throw new ArgumentOutOfRangeException(nameof(disposal), disposal, "Not a disposal method.");
        }

        if (offset.X < 0 || offset.Y < 0 || (long)offset.X + frame.Width > _canvas.Width || (long)offset.Y + frame.Height > _canvas.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The frame does not lie within the canvas.");
        }

        CodecSupport.RequireEncodable(frame, "GIF");
        bool first = _globalTable is null;
        if (first && (long)_canvas.Width * _canvas.Height <= MaximumDifferPixels)
        {
            _differ = new GifFrameDiffer(_canvas, _options.AlphaThreshold);
        }

        PixelPoint place = offset;
        using RasterImage? changes = _differ?.Reduce(frame, ref offset, disposal, _options.MaxColors, cancellationToken);
        using GifFrame reduced = first || changes is null
            ? GifFrame.Create(frame, _options, cancellationToken)
            : GifFrame.TryCreate(changes, _globalTable!, _globalColors!, _globalTransparent, cancellationToken) ?? GifFrame.Create(changes, _options, cancellationToken);
        if (first)
        {
            offset = place;
            _globalTable = reduced.Table;
            _globalColors = reduced.CreateIndex(out _globalTransparent);
            GifEncoder.WriteScreen(_output, _canvas.Width, _canvas.Height, _globalTable);
            if (_options.LoopCount != 1)
            {
                WriteLoop();
            }
        }

        int centiseconds = (int)Math.Min(ushort.MaxValue, Math.Round(delay.TotalMilliseconds / 10, MidpointRounding.AwayFromZero));
        GifEncoder.WriteControl(_output, centiseconds, disposal, reduced.Transparent);
        reduced.WriteImage(_output, offset, !reduced.Table.AsSpan().SequenceEqual(_globalTable), cancellationToken);
    }

    /// <summary>Writes the trailer. No frame can be added afterwards.</summary>
    /// <exception cref="InvalidOperationException">The writer was completed, or no frame was added.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireOpen();
        if (_globalTable is null)
        {
            throw new InvalidOperationException("An animation needs at least one frame.");
        }

        _output.WriteByte(0x3B);
        _output.Flush();
        _completed = true;
    }

    /// <summary>Ends the use of the writer. It writes nothing.</summary>
    public void Dispose()
    {
        _disposed = true;
    }

    private void RequireOpen()
    {
        if (_completed)
        {
            throw new InvalidOperationException("The writer was completed.");
        }
    }

    // The Netscape application extension: 0 plays for ever, n plays the animation n more times after the first.
    // Observed in PowerPoint 16.0 build 20625 on 2026-12-22 (ADR-0006 rule 3): videos made of slides with GIF files
    // whose extension held 0, 1, 2 and 4 played for ever, twice, three and five times; without it once; 259 played
    // more than four times, so both bytes count, the low one first.
    private void WriteLoop()
    {
        _output.Write([0x21, 0xFF, 11]);
        _output.Write("NETSCAPE2.0"u8);
        int repeats = Math.Max(0, _options.LoopCount - 1);
        _output.Write([3, 1, (byte)repeats, (byte)(repeats >> 8), 0]);
    }
}
