// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The hook through which the package layer reports that signed content changed, so that the signature policy of chapter 32
/// (<c>SignatureSavePolicy</c>) can decide what the save does (FR-PKG-208). The package layer knows the structure of the signatures and no
/// cryptography; the policy, its diagnostic (PS3203) and the option to fail the save belong to chapter 32, which implements this interface.
/// </summary>
public interface ISignedContentChangeHook
{
    /// <summary>Called once per save when at least one signature covers a part that changed.</summary>
    /// <param name="change">The change: the signatures, the changed parts and the signatures that cover them.</param>
    /// <returns>
    /// What the save does with the affected signatures. An implementation that fails the save throws before any output is written. A value that
    /// is not defined is treated as <see cref="SignatureChangeAction.Remove"/>.
    /// </returns>
    SignatureChangeAction OnSignedContentChanged(SignedContentChange change);
}
