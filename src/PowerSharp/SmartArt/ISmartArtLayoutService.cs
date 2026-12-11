// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>
/// The service that lays out a SmartArt diagram to regenerate its stored drawing at save time (spec 01 section 3.2,
/// spec 18 section 3.10, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// The interface is empty on purpose: chapter 18 (E18) adds its members as the chapter sketches them and records
/// each addition in <c>PublicAPI.Unshipped.txt</c>. The document core only defines the contract;
/// <c>PowerSharp.Rendering</c> implements it and supplies it through <c>SaveOptions.Layout.SmartArt</c>. The service
/// is optional: without it the core keeps the stored drawing and marks it stale.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface ISmartArtLayoutService
{
}
