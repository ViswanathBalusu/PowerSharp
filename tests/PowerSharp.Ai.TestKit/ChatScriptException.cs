// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// Thrown by a <see cref="ScriptedChatClient"/> when the code under test does not follow the script: a request does not
/// match the expectations of its turn, a request arrives after the script is exhausted, or turns are left over when
/// <see cref="ScriptedChatClient.VerifyAllConsumed"/> runs. It is an MSTest <see cref="AssertFailedException"/>, so the
/// test fails with the message, which names the turn number and the request.
/// </summary>
public sealed class ChatScriptException : AssertFailedException
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The failure message.</param>
    public ChatScriptException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with the exception that caused it.</summary>
    /// <param name="message">The failure message.</param>
    /// <param name="innerException">The cause.</param>
    public ChatScriptException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
