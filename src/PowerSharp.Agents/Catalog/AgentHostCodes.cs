// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>The error codes of spec 41 section 8.1. Their texts are in the code registry (<c>eng/diagnostics/registry.json</c>).</summary>
internal static class AgentHostCodes
{
    /// <summary>The workspace, thread, run, interaction, upload or artifact does not exist for this principal. Whether it exists for another is not told.</summary>
    internal const string WorkspaceNotFound = "PSA4101";

    /// <summary>The workspace already has a running run.</summary>
    internal const string RunInProgress = "PSA4102";

    /// <summary>The run waits for answers, and the request does not answer all of them.</summary>
    internal const string InteractionPending = "PSA4103";

    /// <summary>The response names an interaction that is not open.</summary>
    internal const string InteractionUnknown = "PSA4104";

    /// <summary>The interaction expired, and its run was cancelled.</summary>
    internal const string InteractionExpired = "PSA4105";

    /// <summary>The response does not match the response schema.</summary>
    internal const string InteractionResponseInvalid = "PSA4106";

    /// <summary>The deck changed after the approval was asked for.</summary>
    internal const string ApprovalStale = "PSA4107";

    /// <summary>The run reached its budget.</summary>
    internal const string BudgetExceeded = "PSA4108";

    /// <summary>No model is configured, or the model failed.</summary>
    internal const string ModelUnavailable = "PSA4109";

    /// <summary>The request is malformed, over a limit or carries nothing to do.</summary>
    internal const string InputRejected = "PSA4110";

    /// <summary>The model called a tool that the run does not offer.</summary>
    internal const string ToolNotAllowed = "PSA4111";

    /// <summary>The file is too large, of a type that is not allowed, or over the file count.</summary>
    internal const string UploadRejected = "PSA4112";

    /// <summary>The request names a protocol version that the door does not serve.</summary>
    internal const string ProtocolVersionNotSupported = "PSA4113";

    /// <summary>A store could not read or write.</summary>
    internal const string StoreFailure = "PSA4114";
}
