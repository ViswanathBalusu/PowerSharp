// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>A text body that a page shows, kept for scene metrics and links.</summary>
/// <param name="Ref">The canonical ref of the shape.</param>
/// <param name="Body">The text.</param>
/// <param name="Layout">Its layout; every body is laid out once for a page.</param>
/// <param name="Transform">The matrix from the frame of the layout to the space of the shape matrix.</param>
/// <param name="Links">The hyperlinks.</param>
internal sealed record SceneText(string Ref, TextBody Body, TextLayout Layout, Matrix3x2 Transform, IReadOnlyList<TextLinkArea> Links);

/// <summary>Where a hyperlink of a text is (FR-SCN-147).</summary>
/// <param name="Hyperlink">The hyperlink that a click follows.</param>
/// <param name="Rectangles">The line boxes of the text, in the frame of the layout.</param>
internal sealed record TextLinkArea(Hyperlink Hyperlink, IReadOnlyList<RectangleF> Rectangles);
