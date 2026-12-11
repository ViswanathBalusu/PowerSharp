// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// What <see cref="LoadOptions.PasswordProvider"/> is asked for: the password of one attempt to open an encrypted document (spec 32
/// section 4.1, FR-SEC-003, IR-SEC-003).
/// </summary>
/// <remarks>
/// The request names the document only by its format family. It carries no file name, no content and no hint about the password, so that a
/// host can show a prompt without the library handing out anything of the document (FR-SEC-233).
/// </remarks>
/// <param name="Format">
/// The format family of the encrypted document: <see cref="DocumentFormat.Pptx"/> for an encrypted OOXML package (the inner format is known only
/// after decryption), the member of the PPT family for an encrypted PPT, <see cref="DocumentFormat.Odp"/> or <see cref="DocumentFormat.Otp"/>
/// for an encrypted ODF package.
/// </param>
/// <param name="Attempt">
/// The number of this attempt, from 1. A <see cref="LoadOptions.Password"/> that was tried first and rejected counts as attempt 1, so the
/// first call of the provider after it has attempt 2. A host can prompt "try again" when the number is above 1.
/// </param>
/// <param name="MaxAttempts">The value of <see cref="LoadOptions.MaxPasswordAttempts"/>: the attempt after which the load fails.</param>
public readonly record struct PasswordRequest(DocumentFormat Format, int Attempt, int MaxAttempts);
