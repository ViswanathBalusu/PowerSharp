// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Security;

/// <summary>What a save does with the digital signatures that a presentation was loaded with (FR-SEC-160).</summary>
public enum SignatureSavePolicy
{
    /// <summary>A signature that the save would invalidate is removed, with the warning PS3203.</summary>
    RemoveInvalidated,

    /// <summary>A signature that the save invalidates is written back as it is, with the warning PS3203.</summary>
    KeepInvalid,

    /// <summary>A save that would invalidate a signature fails before any output.</summary>
    Fail,
}

/// <summary>The security options of a save (spec 32 section 3.3).</summary>
public sealed record SecuritySaveOptions
{
    /// <summary>Gets what happens to loaded signatures that the save invalidates. The default is <see cref="SignatureSavePolicy.RemoveInvalidated"/>.</summary>
    public SignatureSavePolicy Signatures { get; init; } = SignatureSavePolicy.RemoveInvalidated;

    /// <summary>
    /// Gets whether a save that would protect the presentation only with weak legacy encryption is refused before any output, with
    /// <see cref="FeatureNotSupportedException"/> (PS3201, FR-SEC-079): a PPT, PPS or POT file with a password, which the format encrypts with RC4, and a
    /// package with <see cref="EncryptionKind.Standard"/> encryption. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>It does not ask for a password: a presentation without one is written as a plain document.</remarks>
    public bool RequireStrongEncryption { get; init; }
}
