// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a password was given for an encrypted document but it is wrong.
/// </summary>
/// <remarks>
/// A missing password is reported with <see cref="EncryptedDocumentException"/> instead. The exception never
/// contains the password.
/// </remarks>
public sealed class InvalidPasswordException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the failure, on one line. It must not contain the password.</param>
    /// <param name="location">Where in the source the encryption was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public InvalidPasswordException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
    }
}
