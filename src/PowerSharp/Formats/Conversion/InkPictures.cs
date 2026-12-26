// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Conversion;

/// <summary>Finds the picture that stands for ink in the formats that have none (spec 22 FR-PPT-366, spec 23 FR-ODP-414).</summary>
internal static class InkPictures
{
    private const int DotsPerInch = 192;

    /// <summary>Gets the picture of ink: that of the file, or one that the service draws when the file has none or the strokes were edited since.</summary>
    /// <param name="shape">The ink, or ink actions, which no service draws.</param>
    /// <param name="service">Draws ink, or <see langword="null"/>.</param>
    /// <param name="cancellation">Cancels the drawing.</param>
    /// <returns>The picture, or <see langword="null"/> when there is none.</returns>
    internal static FramePicture? Find(Shape shape, IInkSnapshotService? service, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(shape);
        FramePicture? stored = FallbackPictureReader.Read(shape);
        if (shape is not InkShape { Traces.Count: > 0 } ink || service is null || (stored is not null && ReferenceEquals(ink.Traces, ink.TracesAsRead)))
        {
            return stored;
        }

        return service.RenderPicture(ink, DotsPerInch, cancellation) is { Picture.IsEmpty: false } drawn
            ? new FramePicture(null, drawn.Picture, drawn.Area, FramePictureSource.Snapshot)
            : stored;
    }
}
