// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a document or file format is not recognized, or is not supported for the requested
/// operation (for example saving to a format that has no writer).
/// </summary>
public sealed class UnsupportedFormatException : PowerSharpException
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that describes the format problem.</param>
    public UnsupportedFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the format problem.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    public UnsupportedFormatException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
