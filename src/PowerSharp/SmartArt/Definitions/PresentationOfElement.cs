// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The data points that a layout node presents (<c>dgm:presOf</c>; SR-SMA-056).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class PresentationOfElement : LayoutElement
{
    internal PresentationOfElement()
    {
    }

    /// <summary>Gets the iteration that selects the points.</summary>
    public Iteration Iteration { get; internal init; }
}
