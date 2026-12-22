// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>The algorithm of a layout node (<c>dgm:alg</c>; SR-SMA-054).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class AlgorithmElement : LayoutElement
{
    private readonly IReadOnlyList<AlgorithmParameter> _parameters = [];

    internal AlgorithmElement()
    {
    }

    /// <summary>Gets the algorithm (<c>@type</c>).</summary>
    public AlgorithmType Type { get; internal init; }

    /// <summary>Gets the revision number of the algorithm (<c>@rev</c>).</summary>
    public uint Revision { get; internal init; }

    /// <summary>Gets the parameters in document order.</summary>
    public IReadOnlyList<AlgorithmParameter> Parameters
    {
        get => _parameters;
        internal init => _parameters = DefinitionList.Copy(value);
    }
}
