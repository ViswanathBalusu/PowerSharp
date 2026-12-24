// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// The version of the deck that the model of a run saw last (FR-AGT-096). Every change of the run is made at this version or not at all, so a batch that was planned
/// from an older deck is rejected with <c>PSA3801</c>, and the model reads again.
/// </summary>
/// <remarks>
/// It grows by what the host told the model: the context of the run, what a tool of PowerSharp read, and what the run changed itself. The error of a stale batch names the
/// present version too, but the model has not seen the deck at that version, so it does not count; neither does anything that the model or an extra tool says.
/// </remarks>
internal sealed class ObservedVersion
{
    // A view nests as deep as the groups of its shapes.
    private const int MaxDepth = 1_024;

    private readonly Lock _lock = new();
    private long? _value;

    internal long? Value
    {
        get
        {
            lock (_lock)
            {
                return _value;
            }
        }
    }

    internal void Observe(long version)
    {
        lock (_lock)
        {
            _value = Math.Max(version, _value ?? version);
        }
    }

    /// <summary>Takes the version that the result of a tool names.</summary>
    internal void Observe(PowerSharpToolFunction tool, ToolOutcome outcome)
    {
        if (!outcome.IsError && ReadVersion(outcome.Json, tool.Annotations.ReadOnly || tool.Name == BuildFromOutlineTool.ToolName ? "version"u8 : "versionAfter"u8) is { } version)
        {
            Observe(version);
        }
    }

    /// <summary>Follows a save, which can fit text and so give the deck another version without anything for the model to see.</summary>
    internal void OnSaved(long before, long after)
    {
        lock (_lock)
        {
            if (_value == before)
            {
                _value = after;
            }
        }
    }

    // Reads a member of the root of a result. A dry run changed nothing, so what it says about the version is not what the model saw.
    private static long? ReadVersion(string json, ReadOnlySpan<byte> member)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = MaxDepth });
        long? version = null;
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            return null;
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            bool isVersion = reader.ValueTextEquals(member);
            bool isDryRun = reader.ValueTextEquals("isDryRun"u8);
            _ = reader.Read();
            if (isVersion && reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out long value))
            {
                version = value;
            }
            else if (isDryRun && reader.TokenType == JsonTokenType.True)
            {
                return null;
            }

            reader.Skip();
        }

        return version;
    }
}
