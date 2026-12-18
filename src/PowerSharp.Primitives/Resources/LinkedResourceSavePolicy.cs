// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// What saving does with linked pictures and linked media, which a presentation refers to by an external target instead of holding
/// their bytes (spec 05 section 3.5, FR-DIA-243). The policy is a member of <c>SaveOptions</c>.
/// </summary>
/// <remarks>
/// <para>
/// The policy changes what is written, never what is read: the targets are fetched only through the resolver of the caller
/// (<see cref="IResourceResolver"/>), which denies every external resource by default (FR-DIA-230).
/// </para>
/// </remarks>
public enum LinkedResourceSavePolicy
{
    /// <summary>
    /// The default. Saving writes every link as it is, resolves nothing and reaches no file or network, so saving an unchanged
    /// presentation again gives the same bytes.
    /// </summary>
    KeepLinks = 0,

    /// <summary>
    /// Before writing, saving resolves each linked picture and each linked medium through the resolver with the purpose of embedding,
    /// stores the content in the package as a part and replaces the link with it. Each conversion, and each link that cannot be
    /// resolved (which stays a link), is reported as a diagnostic (FR-DIA-243).
    /// </summary>
    EmbedResolved = 1,
}
