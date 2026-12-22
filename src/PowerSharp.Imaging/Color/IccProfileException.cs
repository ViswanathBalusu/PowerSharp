// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging;

/// <summary>The exception thrown for an ICC profile that is invalid or unsupported (spec 14 FR-IMG-610, FR-IMG-619); its code is PS1407.</summary>
public sealed class IccProfileException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure, <c>PS1407</c>. It must not be <c>default</c>.</param>
    /// <param name="reason">What is wrong, in one sentence.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    public IccProfileException(DiagnosticCode code, string reason, Exception? innerException = null)
        : base(code, BuildMessage(reason), null, innerException)
    {
        Reason = reason;
    }

    /// <summary>Gets what is wrong, in one sentence.</summary>
    public string Reason { get; }

    private static string BuildMessage(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return "The ICC profile cannot be used: " + reason;
    }
}
