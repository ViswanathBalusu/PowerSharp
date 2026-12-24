// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Vba;

/// <summary>The schemes of VBA project signatures (spec 33 section 4.8). Office writes up to one signature of each beside each other.</summary>
public enum VbaSignatureScheme
{
    /// <summary>The first scheme (<c>\5DigitalSignature</c>, <c>vbaProjectSignature.bin</c>), which hashes with MD5 or SHA-1.</summary>
    Legacy,

    /// <summary>The agile scheme (<c>\5DigitalSignatureEx</c>, <c>vbaProjectSignatureAgile.bin</c>).</summary>
    Agile,

    /// <summary>The V3 scheme (<c>\5DigitalSignatureExt</c>, <c>vbaProjectSignatureV3.bin</c>), which covers more of the project than the others.</summary>
    V3,
}

/// <summary>
/// A stored signature of a VBA project: that it is there, not that it holds. The data is untrusted, and nothing here has checked it.
/// </summary>
public sealed class VbaProjectSignature
{
    private readonly Lazy<byte[]> _data;

    internal VbaProjectSignature(VbaSignatureScheme scheme, string location, bool isPart, Func<byte[]> read)
    {
        Scheme = scheme;
        Location = location;
        IsPart = isPart;
        _data = new Lazy<byte[]>(read, isThreadSafe: true);
    }

    /// <summary>Gets the scheme that the name or the relationship of the signature states.</summary>
    public VbaSignatureScheme Scheme { get; }

    /// <summary>Gets where the signature is stored: the name of a stream of the project's compound file, or of a part of the package.</summary>
    public string Location { get; }

    /// <summary>Gets a value indicating whether the signature is a part of the package beside the project; otherwise it is a stream in the project.</summary>
    public bool IsPart { get; }

    /// <summary>Gets the stored bytes. The first use of a part reads it.</summary>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is larger than a signature may be (PS0511).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The part cannot be read.</exception>
    public ReadOnlyMemory<byte> Data => _data.Value;
}

/// <summary>
/// The signatures that a loaded VBA project is stored with (T33.07.01, FR-VBA-120, FR-VBA-121), the streams of the project first, then the parts of the
/// package, each in the order legacy, agile, V3. A project that was edited has none: its stored signatures no longer fit and are not written (FR-VBA-125).
/// </summary>
/// <remarks>The set says which signatures exist. It does not verify them, so a project with signatures is not to be trusted for that.</remarks>
public sealed class VbaSignatureSet : IReadOnlyList<VbaProjectSignature>
{
    private readonly VbaProjectSignature[] _items;

    internal VbaSignatureSet(IEnumerable<VbaProjectSignature> items)
    {
        _items = [.. items];
    }

    /// <summary>Gets the set of a project without signatures.</summary>
    internal static VbaSignatureSet Empty { get; } = new([]);

    /// <summary>Gets the number of signatures.</summary>
    public int Count => _items.Length;

    /// <summary>Gets a signature.</summary>
    /// <param name="index">The index.</param>
    public VbaProjectSignature this[int index] => _items[index];

    /// <summary>Gets whether the project is stored with a signature of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>Whether there is one.</returns>
    public bool Contains(VbaSignatureScheme scheme)
    {
        return _items.Any(item => item.Scheme == scheme);
    }

    /// <inheritdoc/>
    public IEnumerator<VbaProjectSignature> GetEnumerator()
    {
        return _items.AsEnumerable().GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
