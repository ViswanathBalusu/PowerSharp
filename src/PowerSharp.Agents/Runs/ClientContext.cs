// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agents;

/// <summary>
/// What the application of a client says about the situation (FR-AGT-220). It is words of somebody whom the host does not know: the model gets them as members of the JSON
/// about the deck, inside its marks, and nothing else in the host reads them.
/// </summary>
internal static class ClientContext
{
    private const string Pointer = "/context";

    /// <summary>Checks the texts and their size.</summary>
    /// <exception cref="AgentHostException">An entry is not complete, or all together are larger than allowed (<c>PSA4110</c>).</exception>
    internal static void Validate(IReadOnlyList<ClientContextEntry> entries, AgentHostLimits limits)
    {
        long bytes = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] is not { Description: { } description, Value: { } value } || !HostText.IsWellFormed(description) || !HostText.IsWellFormed(value))
            {
                throw HostErrors.Rejected("An entry of the context has a description and a value, both texts.", Pointer + "/" + i.ToString(CultureInfo.InvariantCulture));
            }

            bytes += Encoding.UTF8.GetByteCount(description) + (long)Encoding.UTF8.GetByteCount(value);
            if (bytes > limits.MaxClientContextBytes)
            {
                throw HostErrors.TooLarge("The context is larger than the host allows.", Pointer);
            }
        }
    }

    /// <summary>Adds the entries that fit into the budget to what the model learns about the deck, and says how many did not.</summary>
    internal static void AddTo(JsonObject root, IReadOnlyList<ClientContextEntry> entries, int maxTokens, ITokenEstimator tokens)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var kept = new JsonArray();
        long left = maxTokens;
        foreach (ClientContextEntry entry in entries)
        {
            long size = tokens.Count(entry.Description) + (long)tokens.Count(entry.Value);
            if (size <= left)
            {
                left -= size;
                kept.Add((JsonNode)new JsonObject { ["description"] = entry.Description, ["value"] = entry.Value });
            }
        }

        int omitted = entries.Count - kept.Count;
        root["clientContext"] = kept;
        if (omitted > 0)
        {
            root["clientContextOmitted"] = omitted;
        }
    }
}
