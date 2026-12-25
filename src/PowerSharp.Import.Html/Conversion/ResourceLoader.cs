// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Html;

/// <summary>An image of the document that the presentation holds now.</summary>
/// <param name="Image">The image; for an SVG image the pair with its raster image.</param>
/// <param name="WidthPoints">The intrinsic width, one CSS pixel for each pixel of a raster image.</param>
/// <param name="HeightPoints">The intrinsic height.</param>
internal sealed record LoadedImage(PresentationImage Image, double WidthPoints, double HeightPoints);

/// <summary>Gets the images of a document: from <c>data:</c> URLs, and from the resolver of the caller for every other address (FR-IMP-400 to FR-IMP-404).</summary>
/// <remarks>
/// The importer opens no file and no connection. The resolver is asked once for an address, with the absolute address; a refusal, an exception, a content that is no image or over the
/// limits leaves the image out with PS3135, whose argument <c>uri</c> has no user information, query and fragment. A document whose base is not a file cannot name files.
/// </remarks>
internal sealed class ResourceLoader : IDisposable
{
    private const double PointsPerPixel = 0.75;
    private const int MaxSvgBytes = 8 * 1024 * 1024;

    private readonly Presentation _presentation;
    private readonly Uri? _baseUri;
    private readonly HtmlImportLimits _limits;
    private readonly LimitGuard _guard;
    private readonly ImportDiagnosticAggregator _diagnostics;
    private readonly Dictionary<string, LoadedImage?> _loaded = new(StringComparer.Ordinal);
    private readonly OperationScope? _scope;
    private readonly ResourceCache? _cache;
    private readonly ResourceResolutionService? _service;

    /// <summary>Initializes the loader of one import.</summary>
    /// <param name="presentation">The presentation that gets the images.</param>
    /// <param name="resolver">The resolver of the caller, or <see langword="null"/>.</param>
    /// <param name="baseUri">The base address, or <see langword="null"/>.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="guard">Counts the resources and checks the cancellation signals.</param>
    /// <param name="diagnostics">Receives PS3135.</param>
    internal ResourceLoader(Presentation presentation, IResourceResolver? resolver, Uri? baseUri, HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator diagnostics)
    {
        _presentation = presentation;
        _baseUri = baseUri;
        _limits = limits;
        _guard = guard;
        _diagnostics = diagnostics;
        if (resolver is null)
        {
            return;
        }

        // What the service would report about an address is reported here, as the import reports it.
        _scope = new OperationScope(
            ResourceLimits.Server with { MaxExternalResources = long.MaxValue, MaxExternalResourceBytes = limits.MaxResourceBytes },
            new DiagnosticsReporter(DiagnosticsSinks.Null) { EmitTelemetry = false },
            cancellation: guard.CancellationToken);
        _cache = new ResourceCache();
        string[] schemes = baseUri is { Scheme: "file" } ? ["http", "https", "file"] : ["http", "https"];
        _service = new ResourceResolutionService(
            new ResourceResolutionOptions { Resolver = resolver, AllowedSchemes = schemes.ToFrozenSet(StringComparer.OrdinalIgnoreCase), DecodeDataUris = false },
            _scope,
            presentation.Blobs,
            _cache);
    }

    /// <summary>Gets the address of an <c>img</c> element: <c>src</c>, else the first candidate of <c>srcset</c>.</summary>
    /// <param name="image">The element.</param>
    /// <returns>The address without white space around it, or <see langword="null"/>.</returns>
    internal static string? AddressOf(HtmlNode image)
    {
        if (image.GetAttribute("src") is { } source && LinkMapper.Clean(source) is { Length: > 0 } address)
        {
            return address;
        }

        ReadOnlySpan<char> set = image.GetAttribute("srcset");
        set = set.TrimStart(" \t\n\f\r,");
        int end = set.IndexOfAny(" \t\n\f\r");
        string first = LinkMapper.Clean((end < 0 ? set : set[..end]).TrimEnd(',').ToString());
        return first.Length > 0 ? first : null;
    }

    /// <summary>Gets the image of an <c>img</c> element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The image, or <see langword="null"/> when there is none, which was reported.</returns>
    internal LoadedImage? Load(HtmlNode element)
    {
        _guard.ThrowIfCancellationRequested();
        if (AddressOf(element) is not { } address)
        {
            Report(string.Empty);
            return null;
        }

        if (_loaded.TryGetValue(address, out LoadedImage? known))
        {
            return known;
        }

        // The guard reports the first resource over the limit.
        LoadedImage? image = _guard.Charge(_limits[HtmlLimitKind.MaxResourceCount], 1) == 1 ? Read(address) : null;
        _loaded.Add(address, image);
        return image;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _scope?.Complete();
        _scope?.Dispose();
        _cache?.Dispose();
    }

    private LoadedImage? Read(string address)
    {
        ReadOnlyMemory<byte> bytes;
        if (DataUrl.IsDataUrl(address))
        {
            if (DataUrl.TryRead(address, _limits.MaxResourceBytes, out _, out byte[] content) != DataUrlStatus.Decoded)
            {
                Report(address);
                return null;
            }

            bytes = content;
        }
        else
        {
            if (_service is null || LinkMapper.Resolve(address, _baseUri) is not { } absolute || Resolve(absolute) is not { } resolved)
            {
                Report(LinkMapper.Resolve(address, _baseUri)?.AbsoluteUri ?? address);
                return null;
            }

            bytes = resolved;
        }

        // The type that the source declares is not trusted; the first bytes tell what the content is.
        LoadedImage? image = Recognize(bytes);
        if (image is null)
        {
            Report(address);
        }

        return image;
    }

    private ReadOnlyMemory<byte>? Resolve(Uri address)
    {
        try
        {
            ResourceOutcome outcome = _service!.ResolveAsync(new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, address.AbsoluteUri), _guard.CancellationToken).AsTask().GetAwaiter().GetResult();
            if (outcome is not { IsResolved: true, Blob: { } blob })
            {
                return null;
            }

            using Stream stream = _presentation.Blobs.Get(blob).OpenRead();
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.GetBuffer().AsMemory(0, (int)bytes.Length);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private LoadedImage? Recognize(ReadOnlyMemory<byte> bytes)
    {
        ImageFormat format = ImageSniffer.DetectFormat(bytes.Span);
        try
        {
            if (format == ImageFormat.Svg)
            {
                if (bytes.Length > MaxSvgBytes)
                {
                    return null;
                }

                var svg = SvgImage.FromBytes(bytes);
                PresentationImage vector = _presentation.Images.AddSvg(svg).Svg;
                return svg.IntrinsicSize is { } size
                    ? new LoadedImage(vector, size.Width.ToPoints(), size.Height.ToPoints())
                    : new LoadedImage(vector, 300 * PointsPerPixel, 150 * PointsPerPixel);
            }

            if (format == ImageFormat.Unknown)
            {
                return null;
            }

            PresentationImage image = _presentation.Images.Add(bytes);
            ImageInfo info = image.Info;
            return info.VectorSizePoints is { } points
                ? new LoadedImage(image, points.Width, points.Height)
                : info is { PixelWidth: > 0, PixelHeight: > 0 } ? new LoadedImage(image, info.PixelWidth * PointsPerPixel, info.PixelHeight * PointsPerPixel) : null;
        }
        catch (Exception exception) when (exception is PowerSharpException and not ResourceLimitExceededException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private void Report(string address)
    {
        _diagnostics.Report(DiagnosticDescriptors.ImportResourceUnavailable, [new KeyValuePair<string, string>("uri", MessageText.Sanitize(Redact(address)))]);
    }

    // No user information, query and fragment, and of a data: URL only its type.
    private static string Redact(string address)
    {
        if (DataUrl.IsDataUrl(address))
        {
            int header = address.AsSpan().IndexOfAny(',', ';');
            return header < 0 ? "data:" : address[..header];
        }

        int end = address.AsSpan().IndexOfAny('?', '#');
        string text = (end < 0 ? address : address[..end]).Replace('\\', '/');
        int authority = text.IndexOf("//", StringComparison.Ordinal);
        if (authority < 0)
        {
            return text;
        }

        int path = text.IndexOf('/', authority + 2);
        int user = text.LastIndexOf('@', path < 0 ? text.Length - 1 : path);
        return user > authority ? new StringBuilder(text).Remove(authority + 2, user - authority - 1).ToString() : text;
    }
}
