// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs.Png;

namespace PowerSharp.Imaging;

/// <summary>
/// Writes an animated PNG frame by frame (W3C PNG Third Edition, section 11.3.6; FR-IMG-234). The first frame is also the image that a
/// reader without support for animations shows. Nothing is buffered beyond the frame that is written, so the stream need not seek.
/// </summary>
/// <remarks>
/// All frames have one colour type and bit depth: <see cref="PngColorMode.Auto"/> writes red, green, blue and alpha. The profile and the
/// resolution of the file are those of the first frame. Call <see cref="Complete"/> to end the file; disposing without it leaves the
/// file unfinished. The stream is not closed.
/// </remarks>
public sealed class ApngWriter : IDisposable
{
    private readonly Stream _output;
    private readonly PixelSize _canvas;
    private readonly PngEncoderOptions _options;
    private readonly int _frameCount;
    private readonly int _loopCount;
    private int _written;
    private long _sequence;
    private bool _completed;
    private bool _disposed;

    /// <summary>Initializes a writer.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="canvas">The size of the canvas, which is the size of the first frame.</param>
    /// <param name="frameCount">The number of frames that will be added; the file names it before the first one.</param>
    /// <param name="options">The options of the pixels.</param>
    /// <param name="loopCount">How many times the animation plays; 0 is for ever.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The stream cannot be written, or the options ask for a palette, which the frames cannot share.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The canvas is empty, there is no frame, or the loop count is negative.</exception>
    public ApngWriter(Stream output, PixelSize canvas, int frameCount, PngEncoderOptions options, int loopCount = 0)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        if (options.ColorMode == PngColorMode.Palette)
        {
            throw new ArgumentException("The frames of an animation cannot have palettes of their own.", nameof(options));
        }

        if (canvas.Width < 1 || canvas.Height < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(canvas), canvas, "The canvas is empty.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(frameCount, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(loopCount);
        _output = output;
        _canvas = canvas;
        _frameCount = frameCount;
        _loopCount = loopCount;
        _options = options.ColorMode == PngColorMode.Auto ? options with { ColorMode = PngColorMode.Rgba } : options;
    }

    /// <summary>Writes a frame.</summary>
    /// <param name="frame">The pixels; the first frame fills the canvas and the others lie within it.</param>
    /// <param name="delay">
    /// How long the frame is shown, at most 65,535 seconds: to the millisecond below 65.5 seconds, and to 1/100, 1/10 or a whole second above.
    /// </param>
    /// <param name="dispose">What happens to the area of the frame before the next one.</param>
    /// <param name="blend">Whether the frame replaces the canvas or is composited over it.</param>
    /// <param name="offset">Where the top-left pixel of the frame goes on the canvas.</param>
    /// <param name="cancellationToken">The token that cancels the write; the file is unusable after a cancellation.</param>
    /// <exception cref="ArgumentOutOfRangeException">The delay or an operation is out of range, or the frame does not fit the canvas.</exception>
    /// <exception cref="InvalidOperationException">The writer was completed, or it has all its frames.</exception>
    public void AddFrame(
        RasterImage frame,
        TimeSpan delay,
        ApngDispose dispose = ApngDispose.None,
        ApngBlend blend = ApngBlend.Source,
        PixelPoint offset = default,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ObjectDisposedException.ThrowIf(_disposed, this);
        ObjectDisposedException.ThrowIf(frame.IsDisposed, frame);
        if (_completed || _written == _frameCount)
        {
            throw new InvalidOperationException("The animation has all its frames.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(delay, TimeSpan.Zero);
        if (!Enum.IsDefined(dispose))
        {
            throw new ArgumentOutOfRangeException(nameof(dispose), dispose, "Not a dispose operation.");
        }

        if (!Enum.IsDefined(blend))
        {
            throw new ArgumentOutOfRangeException(nameof(blend), blend, "Not a blend operation.");
        }

        if (offset.X < 0 || offset.Y < 0 || (long)offset.X + frame.Width > _canvas.Width || (long)offset.Y + frame.Height > _canvas.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The frame does not lie within the canvas.");
        }

        if (_written == 0 && (frame.Width != _canvas.Width || frame.Height != _canvas.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "The first frame has to fill the canvas.");
        }

        PngEncodingPlan plan = PngEncoder.CreatePlan(frame, _options, cancellationToken);
        if (_written == 0)
        {
            PngEncoder.WriteStart(_output, frame, _options, plan);
            Span<byte> control = stackalloc byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(control, (uint)_frameCount);
            BinaryPrimitives.WriteUInt32BigEndian(control[4..], (uint)_loopCount);
            PngEncoder.WriteChunk(_output, "acTL"u8, control);
        }

        WriteControl(frame, delay, dispose, blend, offset);
        if (_written == 0)
        {
            _ = PngEncoder.WriteImageData(_output, frame, _options, plan, PngEncoder.NoSequence, cancellationToken);
        }
        else
        {
            _sequence = PngEncoder.WriteImageData(_output, frame, _options, plan, _sequence, cancellationToken);
        }

        _written++;
    }

    /// <summary>Ends the file. No frame can be added afterwards.</summary>
    /// <exception cref="InvalidOperationException">The writer was completed, or frames are missing.</exception>
    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The writer was completed.");
        }

        if (_written != _frameCount)
        {
            throw new InvalidOperationException("The animation has fewer frames than it was created for.");
        }

        PngEncoder.WriteChunk(_output, "IEND"u8, []);
        _output.Flush();
        _completed = true;
    }

    /// <summary>Ends the use of the writer. It writes nothing.</summary>
    public void Dispose()
    {
        _disposed = true;
    }

    // fcTL: the sequence number, the size and place of the frame, its delay as a fraction, and the two operations.
    private void WriteControl(RasterImage frame, TimeSpan delay, ApngDispose dispose, ApngBlend blend, PixelPoint offset)
    {
        int denominator = 1000;
        long numerator;
        while ((numerator = Round(delay, denominator)) > ushort.MaxValue && denominator > 1)
        {
            denominator /= 10;
        }

        Span<byte> data = stackalloc byte[26];
        BinaryPrimitives.WriteUInt32BigEndian(data, (uint)_sequence++);
        BinaryPrimitives.WriteUInt32BigEndian(data[4..], (uint)frame.Width);
        BinaryPrimitives.WriteUInt32BigEndian(data[8..], (uint)frame.Height);
        BinaryPrimitives.WriteUInt32BigEndian(data[12..], (uint)offset.X);
        BinaryPrimitives.WriteUInt32BigEndian(data[16..], (uint)offset.Y);
        BinaryPrimitives.WriteUInt16BigEndian(data[20..], (ushort)Math.Min(numerator, ushort.MaxValue));
        BinaryPrimitives.WriteUInt16BigEndian(data[22..], (ushort)denominator);
        data[24] = (byte)dispose;
        data[25] = (byte)blend;
        PngEncoder.WriteChunk(_output, "fcTL"u8, data);
    }

    private static long Round(TimeSpan delay, int perSecond)
    {
        long unit = TimeSpan.TicksPerSecond / perSecond;
        return (delay.Ticks / unit) + (delay.Ticks % unit * 2 >= unit ? 1 : 0);
    }
}
