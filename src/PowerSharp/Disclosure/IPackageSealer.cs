// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Disclosure;

/// <summary>
/// Signs what a presentation is saved to (spec 40 FR-ENH-160, T40.23.05). <c>PowerSharp.Provenance</c> implements it, and the operation <c>addProvenance</c> sets it. It holds the signer of
/// the host in memory only: nothing of it is written into a file, a log or a result.
/// </summary>
internal interface IPackageSealer
{
    /// <summary>Copies a finished package of the PPTX family with a signed manifest in it.</summary>
    /// <param name="package">The package: readable and seekable.</param>
    /// <param name="prepared">Receives the package with the space for the manifest; it is written once and read afterwards.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="scope">The save.</param>
    void Seal(Stream package, ISealingSpool prepared, Stream output, OperationScope scope);
}

/// <summary>A place for a package between two steps, which follows the policy of the presentation for data in memory and in temporary files.</summary>
internal interface ISealingSpool
{
    /// <summary>Gets the stream to write the package to.</summary>
    Stream Writer { get; }

    /// <summary>Opens what was written. Nothing can be written afterwards.</summary>
    /// <returns>A readable and seekable stream.</returns>
    Stream OpenRead();
}
