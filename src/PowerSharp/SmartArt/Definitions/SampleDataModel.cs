// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>Sample data of a layout definition (<c>dgm:sampData</c>, <c>dgm:styleData</c>, <c>dgm:clrData</c>; SR-SMA-052). The layout engine does not use it for document content (FR-SMA-078).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class SampleDataModel
{
    internal SampleDataModel()
    {
    }

    /// <summary>Gets a value indicating whether the default data is used (<c>@useDef</c>).</summary>
    public bool UseDefault { get; internal init; }

    /// <summary>Gets the data model, or <see langword="null"/> when the element has none.</summary>
    public SmartArtDataModel? DataModel { get; internal init; }

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}
