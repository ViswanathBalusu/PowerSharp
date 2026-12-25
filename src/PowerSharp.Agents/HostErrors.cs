// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;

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

    /// <summary>The deck has no slide with the reference.</summary>
    internal static AgentHostException UnknownSlide(string pointer)
    {
        return new AgentHostException(PsaCodes.UnknownTarget, "The deck has no such slide.", requestPointer: pointer);
    }

    internal static AgentHostException Rejected(string detail, string? pointer = null, Exception? cause = null)
    {
        return new AgentHostException(AgentHostCodes.InputRejected, detail, requestPointer: pointer, innerException: cause);
    }

    /// <summary>The request goes beyond a bound of FR-AGT-504.</summary>
    internal static AgentHostException TooLarge(string detail, string? pointer = null)
    {
        return new AgentHostException(AgentHostCodes.InputRejected, detail, requestPointer: pointer) { IsTooLarge = true };
    }

    internal static AgentHostException UploadRejected(string detail, Exception? cause = null)
    {
        return new AgentHostException(AgentHostCodes.UploadRejected, detail, innerException: cause);
    }

    /// <summary>An upload is over a bound of the host.</summary>
    internal static AgentHostException UploadTooLarge(string detail)
    {
        return new AgentHostException(AgentHostCodes.UploadRejected, detail) { IsTooLarge = true };
    }

    internal static AgentHostException Store(string? detail = null, Exception? cause = null)
    {
        return new AgentHostException(AgentHostCodes.StoreFailure, detail, innerException: cause);
    }

    internal static AgentHostException ThreadFull()
    {
        return Rejected("The thread has as many messages as the host allows. Start another thread.");
    }

    internal static AgentHostException RunInProgress()
    {
        return new AgentHostException(AgentHostCodes.RunInProgress);
    }

    internal static AgentHostException InteractionPending()
    {
        return new AgentHostException(AgentHostCodes.InteractionPending, "Answer the open questions of the run, or cancel it, before you start another.");
    }

    internal static AgentHostException InteractionUnknown()
    {
        return new AgentHostException(AgentHostCodes.InteractionUnknown);
    }

    internal static AgentHostException InteractionExpired()
    {
        return new AgentHostException(AgentHostCodes.InteractionExpired);
    }

    internal static AgentHostException InvalidResponse(string detail, string pointer)
    {
        return new AgentHostException(AgentHostCodes.InteractionResponseInvalid, detail, requestPointer: pointer);
    }

    internal static AgentHostException Budget(string detail)
    {
        return new AgentHostException(AgentHostCodes.BudgetExceeded, detail);
    }

    /// <summary>The sign-in is over under which a run worked (decision D-149): the last of its limits in time.</summary>
    internal static AgentHostException SignedOut()
    {
        return new AgentHostException(
            AgentHostCodes.BudgetExceeded,
            "The sign-in under which the run worked has ended.",
            "Sign in again and send a new message. What the run changed before stays and can be undone.");
    }

    /// <summary>The text of the cause can hold a key or an address. It is never part of the message (FR-AGT-099).</summary>
    internal static AgentHostException Model(Exception cause)
    {
        return new AgentHostException(AgentHostCodes.ModelUnavailable, innerException: cause);
    }

    internal static AgentHostException Defect(Exception cause)
    {
        return new AgentHostException(PsaCodes.InternalError, "The run has ended; what it changed before stays.", "Try again, or tell the operator the ID of the run.", innerException: cause);
    }
}
