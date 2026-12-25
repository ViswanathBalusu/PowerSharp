// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.OutOfScope;

/// <summary>
/// The out-of-scope register at run time (spec 37 section 3.4, FR-CMP-001): the alternatives of every capability PowerSharp does not provide, looked up by
/// the key of a request. The rows are in <c>OutOfScopeRegister.g.cs</c>, which <c>tools/OutOfScope</c> generates from
/// <c>docs/out-of-scope/register.json</c>; the library reads no JSON and uses no reflection. Exceptions and operation errors that refuse an
/// out-of-scope request take their texts from here (FR-CMP-011, FR-CMP-090).
/// </summary>
/// <remarks>The table is immutable and safe to read from any thread.</remarks>
internal static partial class OutOfScopeRegister
{
    /// <summary>Gets the items of the register, in the order of the register file.</summary>
    public static IReadOnlyList<OutOfScopeItem> Items => s_items;

    /// <summary>Looks an item up by the key of a request, such as <c>swf</c>, <c>ppt95</c> or <c>map-chart-geodata</c>. Keys are compared without regard to case.</summary>
    /// <param name="requestKey">The key. A file extension is passed without its dot.</param>
    /// <param name="item">The item, or <see langword="null"/> when the register has no item with this key.</param>
    /// <returns><see langword="true"/> when the request is out of scope.</returns>
    public static bool TryFind(string? requestKey, [NotNullWhen(true)] out OutOfScopeItem? item)
    {
        if (!string.IsNullOrEmpty(requestKey))
        {
            foreach (OutOfScopeItem candidate in s_items)
            {
                foreach (string key in candidate.RequestKeys)
                {
                    if (string.Equals(key, requestKey, StringComparison.OrdinalIgnoreCase))
                    {
                        item = candidate;
                        return true;
                    }
                }
            }
        }

        item = null;
        return false;
    }

    /// <summary>Looks an item up by its identifier, such as <c>swf-export</c>.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="item">The item, or <see langword="null"/> when the register has no item with this identifier.</param>
    /// <returns><see langword="true"/> when the item exists.</returns>
    public static bool TryFindById(string? id, [NotNullWhen(true)] out OutOfScopeItem? item)
    {
        foreach (OutOfScopeItem candidate in s_items)
        {
            if (string.Equals(candidate.Id, id, StringComparison.Ordinal))
            {
                item = candidate;
                return true;
            }
        }

        item = null;
        return false;
    }

    /// <summary>Returns the item with a request key that must exist (see <see cref="OutOfScopeKeys"/>).</summary>
    /// <param name="requestKey">The key.</param>
    /// <returns>The item.</returns>
    /// <exception cref="InvalidOperationException">The register has no item with the key (a defect of the build; a test covers every key).</exception>
    public static OutOfScopeItem Get(string requestKey)
    {
        return TryFind(requestKey, out OutOfScopeItem? item)
            ? item
            : throw new InvalidOperationException("The out-of-scope register has no item with the request key '" + requestKey + "'.");
    }
}
