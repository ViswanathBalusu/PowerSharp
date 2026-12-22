// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The optimistic concurrency of the agent interface (spec 38 section 6.4, FR-AIX-033, FR-AIX-113): the entity tag that names one version of
/// one presentation, and the check that rejects a batch made against a version that is no longer current.
/// </summary>
/// <remarks>
/// The version alone does not name a presentation: two presentations can be at the same version. A host that serves several keeps the entity
/// tag of the view an agent read and compares the identity part before it applies the agent's batch; within one presentation
/// <see cref="ApplyOptions.IfMatchVersion"/> is the whole guard.
/// </remarks>
internal static class VersionGuard
{
    // The domain-separation prefix of the identity hash.
    private static ReadOnlySpan<byte> IdentityPrefix => "PowerSharp/DeckView/identity"u8;

    /// <summary>Returns the entity tag of a presentation at a version; its form is in the remarks of <see cref="Views.Describer"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="version">The version.</param>
    /// <returns>The entity tag: 16 hexadecimal digits of the identity, a hyphen and the version.</returns>
    internal static string ETagOf(Presentation presentation, long version)
    {
        Span<byte> input = stackalloc byte[IdentityPrefix.Length + 16];
        IdentityPrefix.CopyTo(input);
        _ = presentation.Ids.Seed.TryWriteBytes(input[IdentityPrefix.Length..], bigEndian: true, out _);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(input, hash);
        return Convert.ToHexStringLower(hash[..8]) + "-" + Number(version);
    }

    /// <summary>Checks the version a batch was made against.</summary>
    /// <param name="expected"><see cref="ApplyOptions.IfMatchVersion"/>, or <see langword="null"/> for no guard.</param>
    /// <param name="actual">The version of the presentation.</param>
    /// <returns><see langword="null"/> when the batch may go on; otherwise the <c>PSA3801</c> error that rejects it.</returns>
    internal static OpError? Check(long? expected, long actual)
    {
        if (expected is not long version || version == actual)
        {
            return null;
        }

        return new OpError(
            PsaCodes.StaleRead,
            null,
            null,
            "/ifMatchVersion",
            PsaCodes.Format(
                PsaCodes.StaleRead,
                "The batch expects version " + Number(version) + "; the deck is at version " + Number(actual) + ". Nothing was applied."),
            null,
            [Number(version)],
            Number(actual),
            null);
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
