// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>What a save does with the signatures that signed content changed under (the policy of chapter 32, FR-PKG-208).</summary>
public enum SignatureChangeAction
{
    /// <summary>The signature parts, their relationships and an origin part that has no signature left are removed from the saved package. This is the default.</summary>
    Remove = 0,

    /// <summary>The signature parts are kept although they no longer verify.</summary>
    KeepInvalid = 1,
}
