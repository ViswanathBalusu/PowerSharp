// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai.Tests;

/// <summary>Reads apply requests from JSON.</summary>
internal static class Requests
{
    internal static ApplyRequest Read(string json)
    {
        RequestReadResult result = RequestReader.Read(Encoding.UTF8.GetBytes(json), OperationRegistry.Core);
        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors));
        return result.Request!;
    }
}
