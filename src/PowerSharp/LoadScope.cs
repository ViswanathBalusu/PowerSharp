// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// How much of a document a load builds (spec 07 section 3.4, spec 21 FR-PPTX-035 and the properties-only task of
/// epic 21). <c>LoadOptions.Scope</c> selects it.
/// </summary>
public enum LoadScope
{
    /// <summary>The default. The load builds the whole presentation model.</summary>
    Full = 0,

    /// <summary>
    /// The load reads only the document properties, the custom XML parts and the list of slides, and builds no slide
    /// content. It serves callers that triage large numbers of files; <c>Presentation.Inspect</c> is cheaper still and
    /// builds no model at all.
    /// </summary>
    PropertiesOnly = 1,
}
