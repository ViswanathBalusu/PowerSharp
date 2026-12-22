// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// What a PPTX save does with the thumbnail of the package, <c>docProps/thumbnail</c> (spec 21 sections 3.4, 4.9 and 6.11, FR-PPTX-210 to FR-PPTX-212).
/// It is a member of <see cref="PptxSaveOptions.Thumbnail"/>.
/// </summary>
/// <remarks>
/// The names and values are stable: they appear in the JSON of save requests (<c>thumbnail</c>: <c>preserve</c>, <c>regenerateWhenAvailable</c>,
/// <c>regenerate</c>, <c>remove</c>) and in test expectations. Rendering needs the thumbnail service of <c>SaveOptions.Layout</c>
/// (<see cref="IThumbnailService"/>); the policies that render say what happens without it.
/// </remarks>
public enum ThumbnailPolicy
{
    /// <summary>Keep the thumbnail part that was loaded, even when the first slide changed (<c>PS2117</c> reports that it is stale).</summary>
    Preserve = 0,

    /// <summary>
    /// Render a new thumbnail when the thumbnail service of <c>SaveOptions.Layout</c> is supplied, and otherwise keep the loaded one (the default).
    /// </summary>
    RegenerateWhenAvailable = 1,

    /// <summary>
    /// Render a new thumbnail on every save. A save without a thumbnail service fails with an <see cref="System.InvalidOperationException"/>
    /// (FR-PPTX-210).
    /// </summary>
    Regenerate = 2,

    /// <summary>Write no thumbnail: the part and its package relationship are left out.</summary>
    Remove = 3,
}

/// <summary>
/// How a PPTX save names the parts of a family of numbered parts such as slides, layouts and media (spec 21 sections 3.4 and 6.4, FR-PPTX-063).
/// It is a member of <see cref="PptxSaveOptions.PartNaming"/>.
/// </summary>
/// <remarks>The names and values are stable: they appear in the JSON of save requests (<c>partNaming</c>: <c>preserve</c>, <c>normalize</c>).</remarks>
public enum PartNamingPolicy
{
    /// <summary>
    /// Keep the names that parts were loaded with, and give a new part the lowest free number of its family (the default). It keeps the diff of
    /// two saves small and lets unchanged parts be copied verbatim.
    /// </summary>
    Preserve = 0,

    /// <summary>Renumber every family in document order, as PowerPoint does, so that the names follow the order of the slides.</summary>
    Normalize = 1,
}

/// <summary>
/// What a PPTX save does with a VBA project when the variant it writes cannot carry one (spec 21 sections 3.4 and 4.6, FR-PPTX-161). It is a member
/// of <see cref="PptxSaveOptions.Macros"/>.
/// </summary>
/// <remarks>
/// The names and values are stable: they appear in the JSON of save requests (<c>macros</c>: <c>dropWithWarning</c>, <c>fail</c>). The options of
/// writing the project itself are <c>SaveOptions.Vba</c>.
/// </remarks>
public enum MacroPolicy
{
    /// <summary>Drop the VBA project, its relationship and the macro bindings that depend on it, and report <c>PS2115</c> (the default).</summary>
    DropWithWarning = 0,

    /// <summary>Fail the save with an <see cref="System.InvalidOperationException"/> and write nothing.</summary>
    Fail = 1,
}

/// <summary>What a save as Strict does with content that only the Transitional class can hold (FR-PPTX-184), such as VML drawings. The value of <see cref="PptxSaveOptions.StrictContent"/>.</summary>
/// <remarks>The names and values are stable.</remarks>
public enum StrictContentPolicy
{
    /// <summary>Drop the content and report <c>PS2116</c> (the default).</summary>
    DropWithWarning = 0,

    /// <summary>Fail the save with a <see cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException"/> that carries <c>PS2116</c>, and write nothing.</summary>
    Fail = 1,
}
