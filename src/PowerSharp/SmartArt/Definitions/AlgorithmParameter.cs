// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>One parameter of an algorithm (<c>dgm:param</c>; SR-SMA-054). <see cref="AlgorithmParameterExtensions"/> reads the typed value.</summary>
/// <param name="Id">The identifier (<c>type</c>).</param>
/// <param name="Value">The value as written (<c>val</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly record struct AlgorithmParameter(ParameterId Id, string Value)
{
    private readonly DefinitionPreservation? _preservation;

    /// <summary>Gets what the element keeps only to be written back; the raw identifier of an unknown one is <c>RawValues["type"]</c>.</summary>
    public DefinitionPreservation Preservation
    {
        get => _preservation ?? DefinitionPreservation.None;
        internal init => _preservation = value;
    }
}
