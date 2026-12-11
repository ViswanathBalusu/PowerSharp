// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The service that renders the slide thumbnail a PPTX save stores as <c>docProps/thumbnail</c> (spec 01 section
/// 3.2, spec 21 IR-PPTX-005, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// The interface is empty on purpose: chapter 21 (E21, T21.10.02) adds its members and the request type, and
/// chapter 24 implements it, each addition recorded in <c>PublicAPI.Unshipped.txt</c>. The service is supplied through
/// <c>SaveOptions.Layout.Thumbnail</c>. It is optional: without it the writer keeps the thumbnail it already has.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IThumbnailService
{
}
