// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Encodings.Web;

namespace PowerSharp.Agents.Tests.State;

/// <content>The result is compared with what the host writes, byte for byte.</content>
internal static partial class JsonPatch
{
    private static JavaScriptEncoder Encoder => AgentUiStateJson.Encoder;
}
