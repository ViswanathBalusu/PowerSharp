// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Building;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Pict;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Imaging.Metafiles.Wmf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// Plays enhanced metafiles (EMF, with or without EMF+ records), Windows metafiles (WMF) and version 2 pictures of QuickDraw (PICT) into a display
/// list in points, which any backend draws sharply at any size (spec 14 sections 4.18 to 4.20, FR-IMG-384, RR-IMG-001).
/// </summary>
/// <remarks>The same data with the same options and fonts gives the same commands (RR-IMG-002). The class is thread-safe.</remarks>
public static class MetafileInterpreter
{
    /// <summary>Plays a metafile.</summary>
    /// <param name="data">The bytes of the file.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token that cancels the playback; it takes effect within 100 ms (FR-IMG-704).</param>
    /// <returns>The image. Records that are damaged are left out and reported (PS1408).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ImageDecodeException">The data is no metafile, its header is damaged, or it does not state a size (PS1402).</exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The commands do not fit into the limits of a display list, or a limit was exceeded and <see cref="ImageLimits.Action"/> is <c>Fail</c>.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static VectorImage Interpret(ReadOnlySpan<byte> data, MetafileOptions options, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ct.ThrowIfCancellationRequested();
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        var session = new MetafileSession(options, reporter, ct);
        var header = EmfHeader.Read(data);
        WmfFile? file = header is null ? WmfFile.Read(data, session) : null;
        if (header is null && file is null && PictInterpreter.IsPicture(data) && PictInterpreter.Interpret(data, session) is { } picture)
        {
            return picture;
        }

        if (header is null && file is null)
        {
            const string Reason = "The data has no usable metafile header.";
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageDataCorrupt;
            reporter.ReportAndThrow(descriptor, new ImageDecodeException(descriptor.Code, ImageFormat.Unknown, Reason, 0));
        }

        SizeF size = header?.Size ?? file!.Size;
        var builder = new DisplayListBuilder(size, diagnostics: reporter);
        var canvas = new MetafileCanvas(session, builder, header?.DeviceToPoints ?? file!.DeviceToPoints, new Vector2(options.PixelSize.Width, options.PixelSize.Height));
        Play(canvas, header, file, data);
        return new VectorImage(builder.Build(), size, new RectangleF(0, 0, size.Width, size.Height));
    }

    /// <summary>Plays a metafile that is part of another one.</summary>
    /// <param name="outer">The canvas of the outer metafile, whose clip is open.</param>
    /// <param name="data">The bytes of the metafile.</param>
    /// <param name="place">The matrix from the unit square, which the metafile fills, to the device space of the outer one.</param>
    /// <returns><see langword="false"/> when the data is no metafile.</returns>
    internal static bool PlayNested(MetafileCanvas outer, ReadOnlySpan<byte> data, in Matrix3x2 place)
    {
        MetafileSession session = outer.Session;
        if (session.Nesting >= session.Limits.MaxNestedImages)
        {
            session.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, deduplicationKey: "metafile-nesting");
            return true;
        }

        var header = EmfHeader.Read(data);
        WmfFile? file = header is null ? WmfFile.Read(data, session) : null;
        if (header is null && file is null)
        {
            return false;
        }

        SizeF size = header?.Size ?? file!.Size;
        Matrix3x2 toUser = (header?.DeviceToPoints ?? file!.DeviceToPoints) * Matrix3x2.CreateScale(1f / size.Width, 1f / size.Height) * place;
        if (!MappingTransform.IsFinite(toUser))
        {
            return false;
        }

        session.Nesting++;
        Play(new MetafileCanvas(session, outer.Builder, toUser, outer.PixelCell, outer.Images), header, file, data);
        session.Nesting--;
        return true;
    }

    private static void Play(MetafileCanvas canvas, EmfHeader? header, WmfFile? file, ReadOnlySpan<byte> data)
    {
        if (header is not null)
        {
            EmfPlayer.Play(canvas, header, data);
        }
        else
        {
            WmfPlayer.Play(canvas, file!, data);
        }

        canvas.Finish();
    }
}
