// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Client;

/// <summary>
/// The <c>input_required</c> result (FR-AIS-114): the call ends with questions and a protected state, and the client calls again with the answers and the
/// state. The server keeps no call open meanwhile.
/// </summary>
internal sealed class InputRequiredResult(IReadOnlyDictionary<string, McpQuestion> questions, string requestState) : ToolInterruptedException("The call needs an answer first.")
{
    internal IReadOnlyDictionary<string, McpQuestion> Questions { get; } = questions;

    internal string RequestState { get; } = requestState;
}
