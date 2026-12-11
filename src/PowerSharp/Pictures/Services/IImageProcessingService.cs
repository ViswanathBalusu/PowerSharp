// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Pictures;

/// <summary>
/// The save-time and insert-time image processing service: decoding checks, cropping, downsampling and SVG fallback
/// rendering (spec 01 section 3.2, spec 14 section 3.3, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// The interface is empty on purpose: chapter 14 (E14) adds its members as the chapter sketches them and records
/// each addition in <c>PublicAPI.Unshipped.txt</c>. The document core only defines the contract;
/// <c>PowerSharp.Rendering</c> implements it and supplies it through <c>SaveOptions.Layout.Images</c>. The service
/// is optional: without it the core keeps the declared pictures and reports the diagnostics chapter 14 names.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IImageProcessingService
{
}
