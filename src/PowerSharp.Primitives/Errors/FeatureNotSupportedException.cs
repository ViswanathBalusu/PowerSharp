// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a requested operation is outside the implemented scope of PowerSharp.
/// </summary>
/// <remarks>
/// It is never thrown for content that PowerSharp merely preserves: preserved content round-trips without
/// being understood (spec 01 section 6.4).
/// </remarks>
public sealed class FeatureNotSupportedException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message that names the unsupported operation, on one line. Document text in it must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="location">Where in the source the unsupported operation was requested, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public FeatureNotSupportedException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
    }
}
