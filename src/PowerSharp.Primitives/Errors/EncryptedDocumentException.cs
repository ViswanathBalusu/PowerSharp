// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a document is encrypted and no password was given.
/// </summary>
/// <remarks>A wrong password is reported with <see cref="InvalidPasswordException"/> instead.</remarks>
public sealed class EncryptedDocumentException : PowerSharpException
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that describes the failure.</param>
    public EncryptedDocumentException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the failure.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    public EncryptedDocumentException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
