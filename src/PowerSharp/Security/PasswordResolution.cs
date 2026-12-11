// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security;

/// <summary>
/// Finds the password of an encrypted document from <see cref="LoadOptions.Password"/> and <see cref="LoadOptions.PasswordProvider"/>, within
/// <see cref="LoadOptions.MaxPasswordAttempts"/> attempts (spec 32 section 4.1, FR-SEC-003, FR-SEC-004, IR-SEC-003).
/// </summary>
/// <remarks>
/// <para>
/// The loader of an encrypted container (the OOXML, PPT and ODF decryptors of the stories S32.01, S32.02 and S23) calls
/// <see cref="Unlock"/> with a function that checks one password against the verifier of the container and nothing else, so that a wrong
/// password is found before any package bytes are decrypted (FR-SEC-004). The function keeps the key it derived from the accepted
/// password itself, so that the key is derived once.
/// </para>
/// <para>
/// The attempts run in this order: <see cref="LoadOptions.Password"/> is tried first, as attempt 1; then
/// <see cref="LoadOptions.PasswordProvider"/> is called with the next attempt number, until a password is accepted, the provider returns
/// <see langword="null"/> (the host cancels) or <see cref="LoadOptions.MaxPasswordAttempts"/> verifications have failed. A password that is
/// rejected is never tried twice, and the provider is called at most <see cref="LoadOptions.MaxPasswordAttempts"/> times.
/// </para>
/// <para>
/// The failure depends on whether any password was tried (FR-SEC-003, FR-SEC-004): when none was given, because there is no
/// password and no provider or the provider answered <see langword="null"/> at once, the load fails with
/// <see cref="EncryptedDocumentException"/>; when at least one password was verified and rejected, whether the attempts are used up or the
/// host cancelled a retry, with <see cref="InvalidPasswordException"/>. No message, diagnostic or exception carries a password or its length.
/// </para>
/// </remarks>
internal static class PasswordResolution
{
    /// <summary>
    /// The code of both failures. The registry has no code of its own for a missing or a rejected password yet (spec 32 section 8.2 allocates
    /// PS3201 to PS3212, none of them for this); until chapter 32 registers dedicated ones, the operation error "source is encrypted" of
    /// chapter 31 is the closest registered code. Replace it here, in one place, when they exist.
    /// </summary>
    internal static readonly DiagnosticCode FailureCode = DiagnosticCode.Parse("PSA3103", CultureInfo.InvariantCulture);

    /// <summary>
    /// Finds the password of an encrypted document and returns it, after the verifier accepted it.
    /// </summary>
    /// <param name="options">The load options: the password, the provider and the attempt limit.</param>
    /// <param name="format">The format family of the document, as <see cref="EncryptedContainerInfo.Format"/> reports it; passed to the provider.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="verify">
    /// Checks one password against the verifier of the container and returns whether it is the right one; it decrypts no package bytes. It must
    /// not keep the password. An exception that it throws ends the resolution and propagates.
    /// </param>
    /// <returns>
    /// The accepted password, which the caller owns and disposes. It is a copy when it came from <see cref="LoadOptions.Password"/> (whose
    /// owner may dispose it after the load returns) and the instance that the provider returned otherwise.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="EncryptedDocumentException">No password was given, or the provider cancelled before a password was tried.</exception>
    /// <exception cref="InvalidPasswordException">A password was tried and rejected, and no attempt is left or the provider cancelled.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled before an attempt.</exception>
    /// <exception cref="ObjectDisposedException"><see cref="LoadOptions.Password"/> is disposed.</exception>
    internal static SecretValue Unlock(LoadOptions options, DocumentFormat format, OperationScope scope, Func<SecretValue, bool> verify)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(verify);

        int maxAttempts = options.MaxPasswordAttempts;
        int attempts = 0;

        if (options.Password is { } given && attempts < maxAttempts)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            attempts++;
            if (verify(given))
            {
                return SecretValue.FromChars(given.AsSpan());
            }
        }

        Func<PasswordRequest, SecretValue?>? provider = options.PasswordProvider;
        while (provider is not null && attempts < maxAttempts)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            attempts++;
            SecretValue? candidate = provider(new PasswordRequest(format, attempts, maxAttempts));
            if (candidate is null)
            {
                // The host cancels. The attempt was not verified, so it does not count as a rejected password.
                attempts--;
                break;
            }

            bool accepted = false;
            try
            {
                accepted = verify(candidate);
            }
            finally
            {
                if (!accepted)
                {
                    candidate.Dispose();
                }
            }

            if (accepted)
            {
                return candidate;
            }
        }

        return Fail(scope, format, attempts);
    }

    [DoesNotReturn]
    private static SecretValue Fail(OperationScope scope, DocumentFormat format, int rejected)
    {
        bool anyTried = rejected > 0;
        string message = anyTried
            ? string.Create(CultureInfo.InvariantCulture, $"The password of the {format} document was not accepted ({rejected} attempt(s) failed).")
            : string.Create(CultureInfo.InvariantCulture, $"The {format} document is encrypted and no password was given.");
        var location = new DiagnosticLocation();
        var diagnostic = new Diagnostic
        {
            Code = FailureCode,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Security,
            Message = message,
            Location = location,
        };
        PowerSharpException exception = anyTried
            ? new InvalidPasswordException(FailureCode, message, location)
            : new EncryptedDocumentException(FailureCode, message, location);
        scope.Diagnostics.ReportAndThrow(diagnostic, exception);
        return null!;
    }
}
