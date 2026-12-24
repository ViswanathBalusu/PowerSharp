// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Makes the state events of one stream (FR-AGT-207). A snapshot is the shared state of the host with what the client said that the person looks at, so that the state of the client
/// keeps that member when the snapshot replaces it. No patch of the host is about it.
/// </summary>
internal sealed class StateEvents(ClientState? client)
{
    private readonly byte[]? _client = client is null ? null : AgUiJson.Write(client);

    internal StateSnapshotEvent Snapshot(AgentUiState state)
    {
        byte[] json = Encoding.UTF8.GetBytes(state.ToJson());
        if (_client is null)
        {
            return new StateSnapshotEvent(new RawJson(json));
        }

        // The state always has members, and ends with the bracket.
        ReadOnlySpan<byte> name = ",\"client\":"u8;
        byte[] whole = new byte[json.Length + name.Length + _client.Length];
        json.CopyTo(whole, 0);
        name.CopyTo(whole.AsSpan(json.Length - 1));
        _client.CopyTo(whole, json.Length - 1 + name.Length);
        whole[^1] = (byte)'}';
        return new StateSnapshotEvent(new RawJson(whole));
    }

    internal static StateDeltaEvent Delta(StatePatch patch)
    {
        return new StateDeltaEvent(new RawJson(patch.Utf8Json));
    }
}
