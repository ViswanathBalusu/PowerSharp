// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents;

/// <summary>Makes the failures of the host, so that each kind has one wording and no caller puts text of a client into a message.</summary>
internal static class HostErrors
{
    /// <summary>
    /// The one error for what does not exist, what belongs to somebody else and what is no ID at all (FR-AGT-020). It takes no argument on purpose: nothing in it
    /// may differ between the three.
    /// </summary>
    internal static AgentHostException NotFound()
    {
        return new AgentHostException(AgentHostCodes.WorkspaceNotFound);
    }

    internal static AgentHostException Rejected(string detail, string? pointer = null)
    {
        return new AgentHostException(AgentHostCodes.InputRejected, detail, requestPointer: pointer);
    }

    internal static AgentHostException UploadRejected(string detail, Exception? cause = null)
    {
        return new AgentHostException(AgentHostCodes.UploadRejected, detail, innerException: cause);
    }

    internal static AgentHostException Store(string? detail = null, Exception? cause = null)
    {
        return new AgentHostException(AgentHostCodes.StoreFailure, detail, innerException: cause);
    }
}
