// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Agents;

/// <summary>
/// The way from one shared state to the next as a JSON Patch (RFC 6902) of <c>add</c>, <c>remove</c> and <c>replace</c> operations, of which the first replaces
/// <c>/seq</c> (spec 41 section 6.3, FR-AGT-072). Patches that are applied in order to the JSON of a state give exactly the JSON of the last one.
/// </summary>
public sealed class StatePatch
{
    internal StatePatch(byte[] utf8Json)
    {
        Utf8Json = utf8Json;
    }

    /// <summary>Gets the patch as compact JSON in UTF-8: an array of operations. The same two states always give the same bytes.</summary>
    public ReadOnlyMemory<byte> Utf8Json { get; }

    /// <summary>Returns the patch as compact JSON.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return Encoding.UTF8.GetString(Utf8Json.Span);
    }
}
