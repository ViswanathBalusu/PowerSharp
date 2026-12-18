// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// What a writer does with the branches of an <c>mc:AlternateContent</c> block other than the one whose model content it rewrote, when
/// the model content that came from the selected <c>mc:Choice</c> changed (spec 06 section 4.12, FR-PKG-282). The owning chapter picks
/// the policy for the kind of content it writes; <see cref="MceWriter.WriteEditedAlternateContent"/> applies it.
/// </summary>
/// <remarks>
/// The other <c>mc:Choice</c> elements of the block hold the content as it was before the edit, so they follow the policy of the
/// <c>mc:Fallback</c>: they are kept only with <see cref="Keep"/>. A branch that is dropped is reported with PS0654.
/// </remarks>
public enum AlternateContentWritePolicy
{
    /// <summary>
    /// The owning chapter writes the <c>mc:Fallback</c> again from the edited model through a callback; the other <c>mc:Choice</c>
    /// elements, which a consumer that understands them would prefer to the edited content, are dropped (PS0654).
    /// </summary>
    Regenerate = 0,

    /// <summary>The <c>mc:Fallback</c> and the other <c>mc:Choice</c> elements are written as they were read, whatever they now say.</summary>
    Keep = 1,

    /// <summary>The <c>mc:Fallback</c> and the other <c>mc:Choice</c> elements are left out (PS0654).</summary>
    Drop = 2,
}
