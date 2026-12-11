// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>What happens to the region of a frame before the next frame is drawn (APNG dispose_op; spec 14 section 6.4.5).</summary>
internal enum ApngDispose : byte
{
    /// <summary>The canvas keeps the frame.</summary>
    None = 0,

    /// <summary>The region of the frame is cleared to transparent.</summary>
    Background = 1,

    /// <summary>The region of the frame is restored to what it held before the frame was drawn.</summary>
    Previous = 2,
}

/// <summary>How a frame is combined with the canvas (APNG blend_op; spec 14 section 6.4.5).</summary>
internal enum ApngBlend : byte
{
    /// <summary>All four samples of the frame replace those of the canvas in the region.</summary>
    Source = 0,

    /// <summary>The frame is composited over the canvas with source-over, using its alpha.</summary>
    Over = 1,
}

/// <summary>A piece of frame data in the file: the bytes of one fdAT chunk after its sequence number.</summary>
/// <param name="Offset">The byte offset of the first data byte in the file.</param>
/// <param name="Length">The number of data bytes that are present.</param>
internal readonly record struct ApngDataRun(int Offset, int Length);

/// <summary>One frame of an APNG animation (fcTL and its fdAT chunks).</summary>
internal sealed class ApngFrame
{
    private readonly List<ApngDataRun> _runs = [];

    /// <summary>Initializes a frame.</summary>
    /// <param name="x">The column of the left edge of the frame on the canvas.</param>
    /// <param name="y">The row of the top edge of the frame on the canvas.</param>
    /// <param name="width">The width of the frame in pixels.</param>
    /// <param name="height">The height of the frame in pixels.</param>
    /// <param name="delayNumerator">The numerator of the display time in seconds.</param>
    /// <param name="delayDenominator">The denominator of the display time in seconds; 0 means 100.</param>
    /// <param name="dispose">What happens to the region after the frame is shown.</param>
    /// <param name="blend">How the frame is combined with the canvas.</param>
    /// <param name="usesDefaultImage">Whether the data of the frame is the IDAT chunks (the default image is the first frame).</param>
    internal ApngFrame(int x, int y, int width, int height, ushort delayNumerator, ushort delayDenominator, ApngDispose dispose, ApngBlend blend, bool usesDefaultImage)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        DelayNumerator = delayNumerator;
        DelayDenominator = delayDenominator;
        Dispose = dispose;
        Blend = blend;
        UsesDefaultImage = usesDefaultImage;
    }

    /// <summary>Gets the column of the left edge of the frame on the canvas.</summary>
    internal int X { get; }

    /// <summary>Gets the row of the top edge of the frame on the canvas.</summary>
    internal int Y { get; }

    /// <summary>Gets the width of the frame in pixels.</summary>
    internal int Width { get; }

    /// <summary>Gets the height of the frame in pixels.</summary>
    internal int Height { get; }

    /// <summary>Gets the numerator of the display time in seconds.</summary>
    internal ushort DelayNumerator { get; }

    /// <summary>Gets the denominator of the display time in seconds; 0 means 100.</summary>
    internal ushort DelayDenominator { get; }

    /// <summary>Gets what happens to the region after the frame is shown.</summary>
    internal ApngDispose Dispose { get; }

    /// <summary>Gets how the frame is combined with the canvas.</summary>
    internal ApngBlend Blend { get; }

    /// <summary>Gets a value that tells whether the data of the frame is the IDAT chunks.</summary>
    internal bool UsesDefaultImage { get; }

    /// <summary>Gets the pieces of frame data in file order.</summary>
    internal IReadOnlyList<ApngDataRun> Runs => _runs;

    /// <summary>Gets the byte offset after the last data byte of the frame, for diagnostics.</summary>
    internal long DataEnd { get; private set; }

    /// <summary>Gets the display time of the frame.</summary>
    internal TimeSpan Delay
    {
        get
        {
            long denominator = DelayDenominator == 0 ? 100 : DelayDenominator;
            return TimeSpan.FromTicks(DelayNumerator * TimeSpan.TicksPerSecond / denominator);
        }
    }

    /// <summary>Adds a piece of frame data.</summary>
    /// <param name="run">The piece.</param>
    internal void AddRun(ApngDataRun run)
    {
        _runs.Add(run);
        DataEnd = (long)run.Offset + run.Length;
    }
}

/// <summary>
/// Reads the animation chunks of an APNG file (W3C PNG Third Edition, section 11.3.6 and annex C; FR-IMG-223): acTL gives the play count,
/// every fcTL starts a frame and the fdAT chunks after it hold its image data. The chunks are only recorded here; the decoder inflates
/// the frames that it needs.
/// </summary>
/// <remarks>
/// <para>
/// <b>Frames.</b> The decodable frames are numbered from 0 as <see cref="DecodeOptions.FrameIndex"/> counts them. Frame 0 is always the
/// default image (the IDAT chunks) as stored, for static use. When an fcTL chunk comes before the IDAT chunks the default image is also
/// the first frame of the animation and the animation frames are frames 0, 1, 2 and so on; when the default image is not part of the
/// animation (the first fcTL comes after the IDAT chunks) it is frame 0 with a delay of zero and the animation frames are frames 1, 2 and
/// so on, so <see cref="FrameCount"/> is one more than the number of animation frames. A frame above 0 is the canvas after that animation
/// frame was drawn with the dispose and blend operations of the frames before it applied (<see cref="ApngCompositor"/>).
/// </para>
/// <para>
/// <b>Damage.</b> An acTL without frames, an fcTL that does not fit the canvas (a frame outside it, an empty one, an operation above 2 or
/// 1, or a first frame that is not the whole canvas) and fdAT chunks without a valid fcTL are ignored with PS1402 reported once. A frame
/// without any data bytes is dropped. The number of frames that acTL declares is not trusted: the frames found are counted. Sequence
/// numbers are not checked. Frames above <see cref="ImageLimits.MaxFrames"/> are dropped with PS1416.
/// </para>
/// </remarks>
internal sealed class ApngReader
{
    private const int ControlBytes = 8;
    private const int FrameControlBytes = 26;
    private const int SequenceBytes = 4;

    private readonly DecodeRequest _request;
    private readonly PngHeader _header;
    private readonly List<ApngFrame> _frames = [];
    private List<ApngFrame> _decodable = [];
    private bool _controlSeen;
    private bool _defaultControlSeen;
    private bool _limitReported;
    private ApngFrame? _current;
    private int _firstAnimationIndex;

    /// <summary>Initializes the reader.</summary>
    /// <param name="request">The request of the decode, whose limits and reporter apply.</param>
    /// <param name="header">The header of the image, which gives the canvas.</param>
    internal ApngReader(DecodeRequest request, PngHeader header)
    {
        ArgumentNullException.ThrowIfNull(request);
        _request = request;
        _header = header;
    }

    /// <summary>Gets a value that tells whether the file is an animation with at least one frame; valid after <see cref="Complete"/>.</summary>
    internal bool IsAnimated { get; private set; }

    /// <summary>Gets the number of times the animation plays; 0 means forever.</summary>
    internal int PlayCount { get; private set; }

    /// <summary>Gets the number of decodable frames: 1 for a still image; valid after <see cref="Complete"/>.</summary>
    internal int FrameCount => IsAnimated ? _decodable.Count : 1;

    /// <summary>Gets the index of the first animation frame among the decodable frames: 0 when the default image is a frame, otherwise 1.</summary>
    internal int FirstAnimationIndex => _firstAnimationIndex;

    /// <summary>Gets the frames of the animation in order (without a hidden default image); valid after <see cref="Complete"/>.</summary>
    internal IReadOnlyList<ApngFrame> AnimationFrames => IsAnimated ? _decodable[_firstAnimationIndex..] : [];

    /// <summary>Gets the display time of every decodable frame; empty for a still image.</summary>
    /// <returns>The delays, in frame order; 0 for a default image that is not part of the animation.</returns>
    internal IReadOnlyList<TimeSpan> GetDelays()
    {
        if (!IsAnimated)
        {
            return [];
        }

        List<TimeSpan> delays = new(_decodable.Count);
        for (int index = 0; index < _decodable.Count; index++)
        {
            delays.Add(index < _firstAnimationIndex ? TimeSpan.Zero : _decodable[index].Delay);
        }

        return delays;
    }

    /// <summary>Reads an acTL chunk.</summary>
    /// <param name="data">The data of the chunk.</param>
    /// <param name="offset">The byte offset of the chunk, for diagnostics.</param>
    /// <param name="imageDataSeen">Whether an IDAT chunk came before; acTL must precede the image data.</param>
    internal void ReadControl(ReadOnlySpan<byte> data, long offset, bool imageDataSeen)
    {
        if (_controlSeen || imageDataSeen || data.Length != ControlBytes || BinaryPrimitives.ReadUInt32BigEndian(data) == 0)
        {
            if (!_controlSeen)
            {
                Ignore(PngChunkType.Actl, offset);
            }

            return;
        }

        _controlSeen = true;
        uint plays = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        PlayCount = plays > int.MaxValue ? int.MaxValue : (int)plays;
    }

    /// <summary>Reads an fcTL chunk and starts a frame.</summary>
    /// <param name="data">The data of the chunk.</param>
    /// <param name="offset">The byte offset of the chunk, for diagnostics.</param>
    /// <param name="imageDataSeen">Whether an IDAT chunk came before; an fcTL before it describes the default image.</param>
    internal void ReadFrameControl(ReadOnlySpan<byte> data, long offset, bool imageDataSeen)
    {
        _current = null;
        if (!_controlSeen)
        {
            return;
        }

        bool forDefaultImage = !imageDataSeen;
        if (forDefaultImage)
        {
            if (_defaultControlSeen)
            {
                return;
            }

            _defaultControlSeen = true;
        }

        if (_frames.Count >= _request.Limits.MaxFrames)
        {
            if (!_limitReported)
            {
                _limitReported = true;
                _request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location(offset), deduplicationKey: "frames");
            }

            return;
        }

        if (data.Length != FrameControlBytes)
        {
            ReportCorrupt(offset);
            return;
        }

        uint width = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        uint height = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        uint x = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        uint y = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        byte dispose = data[24];
        byte blend = data[25];
        bool fits = width >= 1 && height >= 1 && (long)x + width <= _header.Width && (long)y + height <= _header.Height;
        if (!fits || dispose > (byte)ApngDispose.Previous || blend > (byte)ApngBlend.Over
            || (forDefaultImage && (x != 0 || y != 0 || width != _header.Width || height != _header.Height)))
        {
            ReportCorrupt(offset);
            return;
        }

        var frame = new ApngFrame(
            (int)x,
            (int)y,
            (int)width,
            (int)height,
            BinaryPrimitives.ReadUInt16BigEndian(data[20..]),
            BinaryPrimitives.ReadUInt16BigEndian(data[22..]),
            (ApngDispose)dispose,
            (ApngBlend)blend,
            usesDefaultImage: forDefaultImage);
        _frames.Add(frame);
        _current = frame;
    }

    /// <summary>Records an fdAT chunk for the frame that the last fcTL started.</summary>
    /// <param name="chunk">The chunk as the chunk reader delivered it.</param>
    internal void ReadFrameData(PngChunk chunk)
    {
        if (_current is not { UsesDefaultImage: false } frame || chunk.Length <= SequenceBytes)
        {
            return;
        }

        frame.AddRun(new ApngDataRun(chunk.DataOffset + SequenceBytes, chunk.Length - SequenceBytes));
    }

    /// <summary>Ends the reading: drops the frames without data and numbers the decodable frames.</summary>
    internal void Complete()
    {
        _current = null;
        List<ApngFrame> frames = [];
        foreach (ApngFrame frame in _frames)
        {
            if (frame.UsesDefaultImage || frame.Runs.Count > 0)
            {
                frames.Add(frame);
            }
        }

        if (!_controlSeen || frames.Count == 0)
        {
            IsAnimated = false;
            _decodable = [];
            return;
        }

        IsAnimated = true;
        _decodable = frames;
        _firstAnimationIndex = 0;
        if (!frames[0].UsesDefaultImage)
        {
            // The default image is not part of the animation: it is frame 0 and the animation starts at frame 1.
            _decodable = [new ApngFrame(0, 0, _header.Width, _header.Height, 0, 1, ApngDispose.None, ApngBlend.Source, usesDefaultImage: true), .. frames];
            _firstAnimationIndex = 1;
        }
    }

    private static DiagnosticLocation Location(long offset)
    {
        return new DiagnosticLocation(PartName: nameof(ImageFormat.Png), ByteOffset: offset);
    }

    private void ReportCorrupt(long offset)
    {
        _request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location(offset), deduplicationKey: "apng");
    }

    private void Ignore(uint type, long offset)
    {
        _request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            Location(offset),
            deduplicationKey: "ignored:" + PngChunkType.ToText(type));
    }
}
