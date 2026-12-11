// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace PowerSharp.Security;

/// <summary>
/// A secret such as a password, held in a pinned buffer that is zeroed when the value is disposed (spec 32 section 3.2, IR-SEC-002).
/// </summary>
/// <remarks>
/// <para>
/// The characters are copied from the caller's span into a pinned array, so that the garbage collector never moves (and leaves copies
/// of) the secret, and the array is cleared with <see cref="CryptographicOperations.ZeroMemory(Span{byte})"/> on
/// <see cref="Dispose"/> (FR-SEC-232). The content is used as UTF-16 code units exactly as given, without normalization (FR-SEC-005).
/// </para>
/// <para>
/// No public member returns the content: there is no string, array or span accessor, <see cref="ToString"/> prints a fixed placeholder
/// and <see cref="object.GetHashCode"/> and <see cref="object.Equals(object)"/> are the reference versions, so that logs, exception messages,
/// diagnostics and telemetry cannot carry the secret (FR-SEC-233). Library code reads the characters through an internal span that is
/// valid until the value is disposed.
/// </para>
/// <para>
/// A caller that creates a value, or receives one from <see cref="ISecretProvider"/>, owns it and disposes it as soon as the operation
/// that needed it has finished. Disposing is idempotent and thread-safe; reading the content of a disposed value throws
/// <see cref="ObjectDisposedException"/>.
/// </para>
/// </remarks>
public sealed class SecretValue : IDisposable
{
    /// <summary>The largest password, in UTF-16 code units, that <c>SetPassword</c> accepts (FR-SEC-005).</summary>
    internal const int MaxPasswordLength = 255;

    /// <summary>The text that <see cref="ToString"/> returns, whatever the content.</summary>
    internal const string RedactedText = "SecretValue(redacted)";

    private char[]? _buffer;

    private SecretValue(char[] buffer)
    {
        _buffer = buffer;
    }

    /// <summary>Gets the number of UTF-16 code units, or zero when the value is disposed.</summary>
    internal int Length => Volatile.Read(ref _buffer)?.Length ?? 0;

    /// <summary>Creates a secret from characters.</summary>
    /// <param name="value">The characters; they are copied, and the caller remains responsible for clearing its own copy. The span may be empty, but a password for <c>SetPassword</c> must not be.</param>
    /// <returns>The new secret, which the caller disposes.</returns>
    public static SecretValue FromChars(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty)
        {
            return new SecretValue([]);
        }

        char[] buffer = GC.AllocateUninitializedArray<char>(value.Length, pinned: true);
        value.CopyTo(buffer);
        return new SecretValue(buffer);
    }

    /// <summary>Clears the content and releases it. Calling it again has no effect.</summary>
    public void Dispose()
    {
        char[]? buffer = Interlocked.Exchange(ref _buffer, null);
        if (buffer is not null)
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(buffer.AsSpan()));
        }
    }

    /// <summary>Returns a fixed placeholder; the content, its length and its state never appear in the text.</summary>
    /// <returns>The text <c>SecretValue(redacted)</c>.</returns>
    public override string ToString()
    {
        return RedactedText;
    }

    /// <summary>Gets the content as a read-only span of UTF-16 code units, valid until the value is disposed.</summary>
    /// <returns>The characters, without normalization.</returns>
    /// <exception cref="ObjectDisposedException">The value is disposed.</exception>
    internal ReadOnlySpan<char> AsSpan()
    {
        char[]? buffer = Volatile.Read(ref _buffer);
        ObjectDisposedException.ThrowIf(buffer is null, typeof(SecretValue));
        return buffer;
    }

    /// <summary>
    /// Checks that the value can be a document password: not empty and at most <see cref="MaxPasswordLength"/> UTF-16 code units (FR-SEC-005).
    /// </summary>
    /// <param name="password">The password; a disposed value counts as unusable.</param>
    /// <param name="paramName">The name of the argument for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The password is empty or longer than <see cref="MaxPasswordLength"/> code units. The message names the rule only, never the content or its length.</exception>
    /// <exception cref="ObjectDisposedException">The value is disposed.</exception>
    internal static void ValidatePassword(SecretValue password, [CallerArgumentExpression(nameof(password))] string? paramName = null)
    {
        ArgumentNullException.ThrowIfNull(password, paramName);
        int length = password.AsSpan().Length;
        if (length == 0)
        {
            throw new ArgumentException("The password must not be empty.", paramName);
        }

        if (length > MaxPasswordLength)
        {
            throw new ArgumentException("The password must not be longer than 255 UTF-16 code units.", paramName);
        }
    }

}
