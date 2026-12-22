// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Mce;

/// <summary>What the <see cref="MceXmlReader"/> does with content in a namespace that it does not understand and that no <c>mc:Ignorable</c> declares ignorable (FR-PKG-239).</summary>
public enum NonIgnorableUnknownPolicy
{
    /// <summary>
    /// The content stays in the processed view, where the format reader hands it to the preservation framework, and the reader reports it
    /// with PS0653, once for each namespace (the default).
    /// </summary>
    PreserveWithWarning,

    /// <summary>
    /// The load fails with <see cref="PowerSharp.Primitives.Diagnostics.UnsupportedFormatException"/> and PS0653 at error severity, as
    /// ECMA-376-3:2015 requires of a conforming consumer.
    /// </summary>
    Error,
}

/// <summary>
/// The options of an <see cref="MceXmlReader"/> (spec 06 section 3.4): which namespaces it understands and how it treats the content that
/// markup compatibility does not allow it to skip.
/// </summary>
public sealed record MceOptions
{
    /// <summary>
    /// Gets the namespaces whose content the reader understands (FR-PKG-262). Their content is kept, <c>mc:Choice</c> elements that require
    /// them can be selected, and <c>mc:MustUnderstand</c> can name them. The default is <see cref="UnderstoodNamespaces.Default"/>.
    /// </summary>
    public UnderstoodNamespaces Understood { get; init; } = UnderstoodNamespaces.Default;

    /// <summary>
    /// Gets what the reader does with elements and attributes in a namespace that is neither understood nor declared ignorable
    /// (FR-PKG-239). The default is <see cref="NonIgnorableUnknownPolicy.PreserveWithWarning"/>.
    /// </summary>
    public NonIgnorableUnknownPolicy NonIgnorableUnknown { get; init; } = NonIgnorableUnknownPolicy.PreserveWithWarning;

    /// <summary>
    /// Gets a value indicating whether <c>mc:MustUnderstand</c> that names a namespace the reader does not understand is reported with
    /// PS0651 as a warning and the namespace is treated as ignorable, where the default is to fail the load (FR-PKG-234). For recovery
    /// only: the document asked that its content not be read without that understanding.
    /// </summary>
    public bool TreatMustUnderstandAsIgnorable { get; init; }

    /// <summary>
    /// Gets a value indicating whether every <c>extLst</c> element in an understood namespace is an application-defined extension element
    /// (ECMA-376-3, 5th edition, December 2015, clause 8; ECMA-376-1, 5th edition, December 2016, clause 10 names <c>extLst</c> as one): markup
    /// compatibility is suspended for its attributes and all its content (ECMA-376-3 clauses 9.2 to 9.4), which the processed view shows as they are
    /// in the input. Nothing there is ignored, unwrapped or selected, <c>mc:MustUnderstand</c> is not examined and unknown namespaces are not reported
    /// with PS0653. A format reader that understands the content of an extension may process it on its own (the note of clause 8). The default is
    /// <see langword="false"/>.
    /// </summary>
    public bool ExtensionListsAreApplicationDefined { get; init; }
}
