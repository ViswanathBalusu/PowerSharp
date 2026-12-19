// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Pictures;

/// <summary>Where the external resources of an SVG image come from and how large its source may be (spec 14 section 3.3).</summary>
/// <param name="BaseUri">The URI that relative references in the image are resolved against, or <see langword="null"/>.</param>
/// <param name="Resolver">What gives the external resources of the image, or <see langword="null"/>, the default, for none: nothing external is ever read without it.</param>
/// <param name="Limits">The limits on the size and the compression ratio of the source, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
public sealed record SvgSourceOptions(Uri? BaseUri = null, IResourceResolver? Resolver = null, ResourceLimits? Limits = null);

/// <summary>
/// The source of an SVG image: its bytes and text, and what its relative and external references are resolved with (spec 14 section 3.3, FR-IMG-094). <see cref="ImageCollection.AddSvg"/> adds it to a
/// presentation.
/// </summary>
/// <remarks>
/// <para>
/// SVGZ data is decompressed under the limits of <see cref="SvgSourceOptions.Limits"/>. The text is UTF-8, UTF-16 with a byte-order mark, or in the encoding that the XML declaration names. UTF-8 bytes
/// are kept exactly; text in another encoding is stored as UTF-8, and its XML declaration then names <c>UTF-8</c>.
/// </para>
/// <para>The object is immutable. The root element is recognized, but the document is not parsed: one that is not well-formed further on is taken as it is.</para>
/// </remarks>
public sealed class SvgImage
{
    // The size of an SVG image that states none: 300 by 150 pixels of 1/96 inch (spec 14 section 6.1.9).
    private const long EmuPerPixel = Length.EmuPerInch / 96;

    private const int BufferSize = 16 * 1024;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private SvgImage(ReadOnlyMemory<byte> data, string text, Size2D intrinsicSize, SvgSourceOptions options)
    {
        Data = data;
        Text = text;
        IntrinsicSize = intrinsicSize;
        BaseUri = options.BaseUri;
        Resolver = options.Resolver;
    }

    /// <summary>Gets the document as UTF-8, decompressed when the source was SVGZ.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the document as text, without a byte-order mark.</summary>
    public string Text { get; }

    /// <summary>Gets the URI that relative references are resolved against, or <see langword="null"/>.</summary>
    public Uri? BaseUri { get; }

    /// <summary>Gets what gives the external resources of the image, or <see langword="null"/> for none.</summary>
    public IResourceResolver? Resolver { get; }

    /// <summary>
    /// Gets the intrinsic size (spec 14 section 6.1.9): the width and height of the root element when they are absolute, otherwise the size of its <c>viewBox</c> in pixels of 1/96 inch, otherwise
    /// 300 by 150 pixels.
    /// </summary>
    public Size2D? IntrinsicSize { get; }

    /// <summary>Makes an SVG image from the bytes of an SVG or SVGZ file.</summary>
    /// <param name="data">The bytes; they are copied.</param>
    /// <param name="options">The base URI, the resolver and the limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The image.</returns>
    /// <exception cref="UnsupportedFormatException">The data is not an SVG document (PS1404).</exception>
    /// <exception cref="ResourceLimitExceededException">The data exceeds a limit.</exception>
    public static SvgImage FromBytes(ReadOnlyMemory<byte> data, SvgSourceOptions? options = null)
    {
        options ??= new SvgSourceOptions();
        using var budget = new ResourceBudget(options.Limits ?? ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), CancellationToken.None);
        _ = budget.Check(LimitIds.MaxInputBytes, data.Length);
        return Create(data.ToArray(), options, budget);
    }

    /// <summary>Makes an SVG image from text.</summary>
    /// <param name="svg">The document.</param>
    /// <param name="options">The base URI, the resolver and the limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The image. Its data is UTF-8, whatever encoding the XML declaration of the text names.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="svg"/> contains a lone surrogate.</exception>
    /// <exception cref="UnsupportedFormatException">The text is not an SVG document (PS1404).</exception>
    /// <exception cref="ResourceLimitExceededException">The text exceeds a limit.</exception>
    public static SvgImage FromText(string svg, SvgSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(svg);
        string text = DeclareUtf8(svg.StartsWith('\uFEFF') ? svg[1..] : svg);
        byte[] bytes;
        try
        {
            bytes = s_strictUtf8.GetBytes(text);
        }
        catch (EncoderFallbackException exception)
        {
            throw new ArgumentException("The text contains a lone surrogate: " + exception.Message, nameof(svg), exception);
        }

        return FromBytes(bytes, options);
    }

    /// <summary>Makes an SVG image from a stream, read from its current position to its end.</summary>
    /// <param name="stream">The SVG or SVGZ data. The stream is not disposed and is not used after the call.</param>
    /// <param name="options">The base URI, the resolver and the limits, or <see langword="null"/> for the defaults.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    /// <exception cref="IOException">The stream failed.</exception>
    /// <exception cref="UnsupportedFormatException">The data is not an SVG document (PS1404).</exception>
    /// <exception cref="ResourceLimitExceededException">The data exceeds a limit.</exception>
    public static SvgImage FromStream(Stream stream, SvgSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(stream));
        }

        options ??= new SvgSourceOptions();
        using var budget = new ResourceBudget(options.Limits ?? ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), CancellationToken.None);
        using var input = new LimitedReadStream(stream, budget, LimitIds.MaxInputBytes, leaveOpen: true);
        return Create(ReadAll(input), options, budget);
    }

    // ---- Implementation ----

    private static SvgImage Create(byte[] source, SvgSourceOptions options, ResourceBudget budget)
    {
        if (source is [0x1F, 0x8B, 0x08, ..])
        {
            source = Inflate(source, budget);
        }
        else
        {
            _ = budget.Check(LimitIds.MaxXmlPartBytes, source.Length);
        }

        (byte[] data, string text) = Decode(source);
        if (ImageSniffer.DetectFormat(data) != ImageFormat.Svg || !ImageSniffer.TryIdentify(data, out ImageInfo? info))
        {
            ThrowNotSvg();
            return null;
        }

        Size2D size = ImageNaturalSize.FromInfo(info) ?? new Size2D(new Length(300 * EmuPerPixel), new Length(150 * EmuPerPixel));
        return new SvgImage(data, text, size, options);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer, BufferSize);
        return buffer.ToArray();
    }

    // The limits of the budget bound both the size of the result and its ratio to the input.
    private static byte[] Inflate(byte[] source, ResourceBudget budget)
    {
        using var memory = new MemoryStream(source, writable: false);
        using var counting = new CountingStream(memory, leaveOpen: true);
        using var gzip = new GZipStream(counting, CompressionMode.Decompress, leaveOpen: true);
        using var monitor = new DecompressionMonitorStream(gzip, counting, budget, declaredSize: null, location: null, leaveOpen: true);
        using var limited = new LimitedReadStream(monitor, budget, LimitIds.MaxXmlPartBytes, leaveOpen: true);
        try
        {
            return ReadAll(limited);
        }
        catch (InvalidDataException exception)
        {
            ThrowNotSvg(exception);
            return [];
        }
    }

    // The document as UTF-8 and as text. Valid UTF-8 is kept byte for byte; anything else is encoded again.
    private static (byte[] Data, string Text) Decode(byte[] source)
    {
        Encoding? encoding = source switch
        {
            [0xFF, 0xFE, ..] => Encoding.Unicode,
            [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode,
            [0xEF, 0xBB, 0xBF, ..] => null,
            _ => GetDeclaredEncoding(source),
        };

        string text;
        if (encoding is null)
        {
            try
            {
                text = s_strictUtf8.GetString(source);
                return (source, text.StartsWith('\uFEFF') ? text[1..] : text);
            }
            catch (DecoderFallbackException)
            {
                // Damaged UTF-8: the replacement character stands for what cannot be read, so that the data and the text agree.
                encoding = Encoding.UTF8;
            }
        }

        text = encoding.GetString(source);
        text = DeclareUtf8(text.StartsWith('\uFEFF') ? text[1..] : text);
        return (Encoding.UTF8.GetBytes(text), text);
    }

    // The encoding that the XML declaration names, or null for UTF-8 and for a name that the framework does not know, which is read as UTF-8.
    private static Encoding? GetDeclaredEncoding(ReadOnlySpan<byte> source)
    {
        string head = Encoding.Latin1.GetString(source[..Math.Min(source.Length, 1024)]);
        if (!TryFindEncoding(head, out Range range))
        {
            return null;
        }

        string name = head[range];
        try
        {
            Encoding found = CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);

            // The declaration was read as one byte for each character, so a name of UTF-16 or UTF-32 cannot be true.
            return found.CodePage is 65001 or 1200 or 1201 or 12000 or 12001 ? null : found;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // The text with an XML declaration that names UTF-8 when it names another encoding.
    private static string DeclareUtf8(string text)
    {
        return TryFindEncoding(text, out Range range) && !text.AsSpan(range).Equals("utf-8", StringComparison.OrdinalIgnoreCase)
            ? string.Concat(text.AsSpan(..range.Start.Value), "UTF-8", text.AsSpan(range.End.Value..))
            : text;
    }

    // Finds the value of the encoding pseudo-attribute of the XML declaration at the start of the text.
    private static bool TryFindEncoding(ReadOnlySpan<char> text, out Range range)
    {
        range = default;
        if (!text.StartsWith("<?xml", StringComparison.Ordinal) || text.Length < 6 || !char.IsWhiteSpace(text[5]))
        {
            return false;
        }

        int end = text.IndexOf("?>", StringComparison.Ordinal);
        int at = end < 0 ? -1 : text[..end].IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }

        int position = SkipWhitespace(text, at + "encoding".Length, end);
        if (position >= end || text[position] != '=')
        {
            return false;
        }

        position = SkipWhitespace(text, position + 1, end);
        if (position >= end || text[position] is not ('"' or '\''))
        {
            return false;
        }

        int length = text[(position + 1)..end].IndexOf(text[position]);
        if (length <= 0)
        {
            return false;
        }

        range = (position + 1)..(position + 1 + length);
        return true;
    }

    private static int SkipWhitespace(ReadOnlySpan<char> text, int position, int end)
    {
        while (position < end && char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }

    [DoesNotReturn]
    private static void ThrowNotSvg(Exception? inner = null)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        DiagnosticsOptions.Default.CreateReporter().ReportAndThrow(
            descriptor,
            new UnsupportedFormatException(descriptor.Code, "The data is not an SVG document: no svg root element was found.", innerException: inner));
    }
}
