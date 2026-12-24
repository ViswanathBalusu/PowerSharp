// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>
/// A request to the agent host failed (spec 41 section 8.1). <see cref="PowerSharpException.Code"/> is one of <c>PSA4101</c> to <c>PSA4114</c>, or the code of
/// the chapter that raised the failure, and <see cref="Hint"/> says what to do. Both and the message can go to a client: they hold no path, no key, no name of
/// a file or a person, and no stack trace.
/// </summary>
/// <remarks>
/// <see cref="Exception.InnerException"/> is for the log of the operator. It can name a path of the server and must not reach a client; nor must
/// <see cref="Exception.ToString"/>, which includes it.
/// </remarks>
public sealed class AgentHostException : PowerSharpException
{
    /// <summary>Creates the exception of a registered code: its message is the text of the code, followed by the detail.</summary>
    /// <param name="code">The code, <c>PSA</c> and four digits.</param>
    /// <param name="detail">What is specific to this failure, in the words of the program, or <see langword="null"/>. It must not hold text of a client, a deck or an exception.</param>
    /// <param name="hint">What to do, or <see langword="null"/> for the hint of the code.</param>
    /// <param name="requestPointer">The JSON Pointer of the member of the request that is wrong, or <see langword="null"/>.</param>
    /// <param name="innerException">The cause, for the log of the operator, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a registered operation error code.</exception>
    public AgentHostException(string code, string? detail = null, string? hint = null, string? requestPointer = null, Exception? innerException = null)
        : this(PsaCodes.Get(code), detail, hint, requestPointer, innerException)
    {
    }

    private AgentHostException(CodeInfo info, string? detail, string? hint, string? requestPointer, Exception? innerException)
        : base(info.Code, string.IsNullOrEmpty(detail) ? info.MessageTemplate : info.MessageTemplate + " " + detail, null, innerException)
    {
        Hint = hint ?? info.Remediation;
        RequestPointer = requestPointer;
    }

    /// <summary>Gets what to do about the failure.</summary>
    public string Hint { get; }

    /// <summary>Gets the JSON Pointer of the member of the request that is wrong, or <see langword="null"/>.</summary>
    public string? RequestPointer { get; }

    /// <summary>
    /// Gets a value indicating whether the request goes beyond a bound of <see cref="AgentHostLimits"/> on sizes and counts. A door that speaks HTTP answers with 413 then, and
    /// with 400 for every other <c>PSA4110</c>.
    /// </summary>
    public bool IsTooLarge { get; init; }
}
