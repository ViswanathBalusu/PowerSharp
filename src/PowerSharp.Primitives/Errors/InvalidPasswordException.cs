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
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that describes the failure. It must not contain the password.</param>
    public InvalidPasswordException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the failure. It must not contain the password.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    public InvalidPasswordException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
