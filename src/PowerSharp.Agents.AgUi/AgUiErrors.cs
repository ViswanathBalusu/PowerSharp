// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents.AgUi;

/// <summary>Makes the failures that the adapter itself finds. No text of a client is in them, as in those of the host.</summary>
internal static class AgUiErrors
{
    private const string InteractionPending = "PSA4103";
    private const string InteractionUnknown = "PSA4104";
    private const string InputRejected = "PSA4110";
    private const string ProtocolVersionNotSupported = "PSA4113";
    private const string NotFound = "PSA4101";
    private const string Unforeseen = "PSA3809";

    internal static AgentHostException Malformed(string pointer, string detail)
    {
        return new AgentHostException(InputRejected, detail, requestPointer: pointer);
    }

    internal static AgentHostException TooLarge(string pointer, string detail)
    {
        return new AgentHostException(InputRejected, detail, requestPointer: pointer) { IsTooLarge = true };
    }

    internal static AgentHostException BodyTooLarge()
    {
        return new AgentHostException(InputRejected, "The request is larger than the server allows.") { IsTooLarge = true };
    }

    internal static AgentHostException NothingToDo()
    {
        return new AgentHostException(
            InputRejected, "The request brings no new message of the person and no answer to a question.", "Send a new user message, or a resume entry for each open interrupt.");
    }

    internal static AgentHostException UnsupportedVersion()
    {
        return new AgentHostException(ProtocolVersionNotSupported, "This endpoint speaks AG-UI " + RunAgentInputReader.ProtocolVersion + ".", requestPointer: "/protocolVersion");
    }

    internal static AgentHostException UnknownThread()
    {
        return new AgentHostException(NotFound);
    }

    internal static AgentHostException UnknownInterrupt()
    {
        return new AgentHostException(InteractionUnknown, requestPointer: "/resume");
    }

    internal static AgentHostException OpenInterrupts()
    {
        return new AgentHostException(InteractionPending, "Answer the open interrupts, or cancel the run, before you go on.");
    }

    /// <summary>Makes the same failure of the host with another place in the request: the client knows its own request and not that of the host.</summary>
    internal static AgentHostException At(string pointer, AgentHostException exception)
    {
        // The exception puts the text of the code before its detail.
        string code = exception.Code.ToString();
        string text = new AgentHostException(code).Message;
        string detail = exception.Message.StartsWith(text, StringComparison.Ordinal) ? exception.Message[text.Length..].TrimStart() : exception.Message;
        return new AgentHostException(code, detail, exception.Hint, pointer, exception.InnerException) { IsTooLarge = exception.IsTooLarge };
    }

    /// <summary>Makes the failure that a client learns of when something broke that nobody foresaw. Nothing of the exception is in it (SR-AGT-030).</summary>
    internal static AgentHostException Defect(Exception exception)
    {
        return exception as AgentHostException
            ?? new AgentHostException(Unforeseen, "The run has ended; what it changed before stays.", "Try again, or tell the operator when it happened.", innerException: exception);
    }
}
