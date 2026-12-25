// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Sanitization;

namespace PowerSharp.Inspection;

/// <summary>
/// One kind of hidden, personal, embedded or unused data that <c>Inspect</c> reports (spec 40 FR-ENH-080): the items of the requirement in
/// its order, with the unused masters, layouts and media as three members, plus <see cref="AiContentWithoutDisclosure"/> (FR-ENH-165).
/// </summary>
/// <remarks>
/// The values are explicit and never change, so a stored value stays valid; they also give the order of the findings in a report.
/// <see cref="InspectionCategoryExtensions.GetSanitizeCategory(InspectionCategory)"/> returns the sanitize option that removes a category.
/// </remarks>
public enum InspectionCategory
{
    /// <summary>Comments, legacy and modern, with their authors.</summary>
    Comments = 0,

    /// <summary>Speaker notes.</summary>
    SpeakerNotes = 1,

    /// <summary>Slides that are hidden from the show.</summary>
    HiddenSlides = 2,

    /// <summary>Shapes that are hidden.</summary>
    HiddenShapes = 3,

    /// <summary>Content whose effective bounds lie fully outside the slide.</summary>
    OffSlideContent = 4,

    /// <summary>Shapes that later opaque shapes cover.</summary>
    CoveredShapes = 5,

    /// <summary>Text below the smallest size or the least opacity of the <see cref="InspectionOptions"/>.</summary>
    TinyOrTransparentText = 6,

    /// <summary>Personal data in the document properties: author, last modified by, company and manager.</summary>
    PersonalDocumentProperties = 7,

    /// <summary>Custom document properties.</summary>
    CustomProperties = 8,

    /// <summary>Custom XML parts.</summary>
    CustomXmlParts = 9,

    /// <summary>Embedded files and OLE packages.</summary>
    EmbeddedObjects = 10,

    /// <summary>Links to external files and URLs.</summary>
    ExternalLinks = 11,

    /// <summary>Macros (the VBA project).</summary>
    Macros = 12,

    /// <summary>Recordings and slide timings.</summary>
    RecordingsAndTimings = 13,

    /// <summary>Embedded fonts.</summary>
    EmbeddedFonts = 14,

    /// <summary>The thumbnail picture of the document.</summary>
    Thumbnails = 15,

    /// <summary>Revision and creation IDs, including revision information parts.</summary>
    RevisionAndCreationIds = 16,

    /// <summary>Slide masters that no used layout belongs to.</summary>
    UnusedMasters = 17,

    /// <summary>Slide layouts that no slide uses.</summary>
    UnusedLayouts = 18,

    /// <summary>Media parts that no element references.</summary>
    UnusedMedia = 19,

    /// <summary>Sensitivity labels.</summary>
    SensitivityLabels = 20,

    /// <summary>
    /// AI-generated content that carries no disclosure (FR-ENH-165, rule PSL4020). A policy decides whether the content needs one, so this
    /// category is not among the <see cref="InspectionOptions.DefaultCategories"/>.
    /// </summary>
    AiContentWithoutDisclosure = 21,

    /// <summary>
    /// The operation log (FR-ENH-263): the one that the package holds and the one in memory, which a save with
    /// <see cref="PowerSharp.Formats.Pptx.PptxSaveOptions.EmbedOperationLog"/> would write. It holds texts that no slide shows any more and the names of the actors.
    /// </summary>
    OperationLog = 22,
}

/// <summary>Members of <see cref="InspectionCategory"/> that are not part of the enum itself.</summary>
public static class InspectionCategoryExtensions
{
    /// <summary>
    /// Returns the <see cref="SanitizeCategory"/> that removes the data of an inspection category (FR-ENH-081). Every category has exactly one;
    /// all categories except <see cref="InspectionCategory.AiContentWithoutDisclosure"/> map to the sanitize category of the same name.
    /// </summary>
    /// <param name="category">The inspection category.</param>
    /// <returns>The sanitize category.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="category"/> is not a member of <see cref="InspectionCategory"/>.</exception>
    public static SanitizeCategory GetSanitizeCategory(this InspectionCategory category)
    {
        return category switch
        {
            InspectionCategory.Comments => SanitizeCategory.Comments,
            InspectionCategory.SpeakerNotes => SanitizeCategory.SpeakerNotes,
            InspectionCategory.HiddenSlides => SanitizeCategory.HiddenSlides,
            InspectionCategory.HiddenShapes => SanitizeCategory.HiddenShapes,
            InspectionCategory.OffSlideContent => SanitizeCategory.OffSlideContent,
            InspectionCategory.CoveredShapes => SanitizeCategory.CoveredShapes,
            InspectionCategory.TinyOrTransparentText => SanitizeCategory.TinyOrTransparentText,
            InspectionCategory.PersonalDocumentProperties => SanitizeCategory.PersonalDocumentProperties,
            InspectionCategory.CustomProperties => SanitizeCategory.CustomProperties,
            InspectionCategory.CustomXmlParts => SanitizeCategory.CustomXmlParts,
            InspectionCategory.EmbeddedObjects => SanitizeCategory.EmbeddedObjects,
            InspectionCategory.ExternalLinks => SanitizeCategory.ExternalLinks,
            InspectionCategory.Macros => SanitizeCategory.Macros,
            InspectionCategory.RecordingsAndTimings => SanitizeCategory.RecordingsAndTimings,
            InspectionCategory.EmbeddedFonts => SanitizeCategory.EmbeddedFonts,
            InspectionCategory.Thumbnails => SanitizeCategory.Thumbnails,
            InspectionCategory.RevisionAndCreationIds => SanitizeCategory.RevisionAndCreationIds,
            InspectionCategory.UnusedMasters => SanitizeCategory.UnusedMasters,
            InspectionCategory.UnusedLayouts => SanitizeCategory.UnusedLayouts,
            InspectionCategory.UnusedMedia => SanitizeCategory.UnusedMedia,
            InspectionCategory.SensitivityLabels => SanitizeCategory.SensitivityLabels,
            InspectionCategory.AiContentWithoutDisclosure => SanitizeCategory.AiGenerationRecords,
            InspectionCategory.OperationLog => SanitizeCategory.OperationLog,
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, "The value is not a member of InspectionCategory."),
        };
    }

    // The members in value order; used by InspectionOptions.
    internal static IReadOnlyList<InspectionCategory> All { get; } = Enum.GetValues<InspectionCategory>();
}
