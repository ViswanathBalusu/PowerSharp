// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;

namespace PowerSharp.SmartArt;

/// <summary>
/// The service that lays out a SmartArt diagram without PowerPoint (spec 01 section 3.2, spec 18 section 3.10, IR-ARC-008, FR-SMA-150).
/// </summary>
/// <remarks>
/// The document core only defines the contract; <c>PowerSharp.Rendering</c> implements it and supplies it through <c>SaveOptions.Layout.SmartArt</c>. The service
/// is optional: without it the core keeps the stored drawing and marks it stale. An implementation is safe to use from several threads for different presentations.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface ISmartArtLayoutService
{
    /// <summary>Lays out the diagram of a frame. The model does not change (FR-SMA-151).</summary>
    /// <param name="frame">The frame. Its size is the size of the diagram.</param>
    /// <param name="request">What the result holds.</param>
    /// <param name="ct">Cancels the layout.</param>
    /// <returns>The shapes in frame coordinates, how the text fits, and what was wrong with the definition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct);
}
