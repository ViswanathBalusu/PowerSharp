// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Hashing;
using System.Text;

namespace PowerSharp.SmartArt;

/// <summary>
/// The key that names a node within its diagram, for example in element references (spec 18 section 3.6, FR-SMA-025). It is derived from the
/// model ID alone, so it survives edits, saves and reloads.
/// </summary>
/// <param name="Value">The number; it is not negative.</param>
public readonly record struct SmartArtNodeKey(long Value)
{
    private const uint HashBase = 1_000_000_000;

    /// <summary>Returns the digits of the key, as they are in a reference.</summary>
    /// <returns>The digits.</returns>
    public override string ToString()
    {
        return Value.ToString(CultureInfo.InvariantCulture);
    }

    // The key before collisions are resolved: an integer ID is its own key, and any other ID is hashed into 1,000,000,000 to 1,999,999,999.
    internal static SmartArtNodeKey FromModelId(string modelId)
    {
        return int.TryParse(modelId, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? new SmartArtNodeKey(number)
            : new SmartArtNodeKey(HashBase + (XxHash32.HashToUInt32(Encoding.UTF8.GetBytes(modelId.ToUpperInvariant())) % HashBase));
    }
}
