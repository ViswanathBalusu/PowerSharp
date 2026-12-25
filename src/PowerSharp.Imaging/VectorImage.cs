// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging;

/// <summary>An interpreted vector image (spec 14 section 3.5, RR-IMG-001): its drawing commands in points, to be imported as a sub-list and scaled to the destination.</summary>
/// <param name="Content">The commands. The origin is the top-left corner of the image, x points to the right and y down.</param>
/// <param name="Size">The natural size in points.</param>
/// <param name="Bounds">The part of the space of <paramref name="Content"/> that is the image.</param>
public sealed record VectorImage(DisplayList Content, SizeF Size, RectangleF Bounds);
