// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Security;

namespace PowerSharp;

// The security settings of the presentation (spec 32 section 3.3, T32.03.05). They exist for the whole life of the presentation but are
// created when they are first read: most presentations are not encrypted, and creating a node that is attached to its owner is not a
// mutation.
public sealed partial class Presentation
{
    private SecuritySettings? _security;

    /// <summary>
    /// Gets the security settings: the password encryption (IR-SEC-001). Never <see langword="null"/>; the presentation owns them for its
    /// whole life.
    /// </summary>
    public SecuritySettings Security => Volatile.Read(ref _security) ?? CreateOwned(ref _security, new SecuritySettings());

    /// <summary>Gets the security settings if they were created, without creating them.</summary>
    internal SecuritySettings? ExistingSecurity => Volatile.Read(ref _security);
}
