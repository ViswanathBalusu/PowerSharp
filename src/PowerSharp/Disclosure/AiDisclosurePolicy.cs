// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Disclosure;

/// <summary>Which disclosure AI-generated content needs (spec 40 FR-ENH-165, FR-ENH-914). It is a rule of the organization and not legal advice.</summary>
public enum AiDisclosurePolicy
{
    /// <summary>None: nothing is reported.</summary>
    None = 0,

    /// <summary>A visible text on each slide with such content: the one of <see cref="DisclosureStamper"/>, or any text that has the words of the options.</summary>
    VisibleText = 1,

    /// <summary>A C2PA manifest in the presentation.</summary>
    Manifest = 2,

    /// <summary>Either of the two.</summary>
    VisibleTextOrManifest = 3,
}
