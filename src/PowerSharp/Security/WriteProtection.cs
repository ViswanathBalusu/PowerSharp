// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// What a presentation states about its write protection ("password to modify"): the hash algorithm, the number of hash iterations and the form of the
/// verifier. It carries no salt, hash or password (spec 32 section 3.3, FR-SEC-090, FR-SEC-094).
/// </summary>
/// <param name="AlgorithmName">
/// The hash algorithm: the <c>algorithmName</c> of the ISO form, such as <c>SHA-512</c>; for the legacy form the name of the CryptoAPI hash that
/// <c>cryptAlgorithmSid</c> numbers, or an empty string when it names none.
/// </param>
/// <param name="SpinCount">The number of hash iterations (<c>spinValue</c>, or <c>spinCount</c> of the legacy form), limited to <see cref="int.MaxValue"/>; 0 when the file states none.</param>
/// <param name="IsLegacyForm"><see langword="true"/> for the legacy form of ECMA-376 1st edition, <see langword="false"/> for the ISO form.</param>
public sealed record WriteProtection(string AlgorithmName, int SpinCount, bool IsLegacyForm);
