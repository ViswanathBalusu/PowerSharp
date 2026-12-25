// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Sanitization;

/// <summary>
/// One kind of hidden or personal data that <c>Sanitize</c> can remove (spec 40 FR-ENH-082): one member for each
/// <see cref="PowerSharp.Inspection.InspectionCategory"/>, plus <see cref="PiiRedaction"/>, <see cref="OleExecutables"/> and <see cref="UnsafeLinks"/>.
/// </summary>
/// <remarks>
/// <para>
/// An inspection finding names the sanitize category that removes it (FR-ENH-081, <see cref="PowerSharp.Inspection.InspectionFinding.SanitizeCategory"/>).
/// The values are explicit and never change, so a stored value stays valid.
/// </para>
/// <para>
/// <see cref="SanitizeOptions"/> selects the categories and <see cref="SanitizeResult"/> reports the removals; the removers arrive with the
/// tasks after T40.14.01.
/// </para>
/// </remarks>
public enum SanitizeCategory
{
    /// <summary>Comments and the list of comment authors.</summary>
    Comments = 0,

    /// <summary>Speaker notes (the notes slides).</summary>
    SpeakerNotes = 1,

    /// <summary>Slides that are hidden from the show.</summary>
    HiddenSlides = 2,

    /// <summary>Shapes that are hidden.</summary>
    HiddenShapes = 3,

    /// <summary>Content whose bounds lie fully outside the slide.</summary>
    OffSlideContent = 4,

    /// <summary>Shapes that later opaque shapes cover.</summary>
    CoveredShapes = 5,

    /// <summary>Text that is tiny or nearly transparent.</summary>
    TinyOrTransparentText = 6,

    /// <summary>Personal data in the document properties (author, last modified by, company, manager).</summary>
    PersonalDocumentProperties = 7,

    /// <summary>Custom document properties.</summary>
    CustomProperties = 8,

    /// <summary>Custom XML parts.</summary>
    CustomXmlParts = 9,

    /// <summary>
    /// Embedded files and OLE packages (an OLE object is replaced by its preview picture), and the workbooks of charts. A chart keeps the values that it shows, but there is no
    /// workbook any more to edit its data in: <see cref="PowerSharp.Charts.ChartData.HasWorkbook"/> is <see langword="false"/>, and an application says that the data is not available.
    /// </summary>
    EmbeddedObjects = 10,

    /// <summary>Links to external files and URLs, also those of charts to their workbooks. Such a chart keeps the values that it shows and cannot be updated any more.</summary>
    ExternalLinks = 11,

    /// <summary>Macros (the VBA project).</summary>
    Macros = 12,

    /// <summary>Recordings (narration, ink replay) and slide timings.</summary>
    RecordingsAndTimings = 13,

    /// <summary>Embedded fonts.</summary>
    EmbeddedFonts = 14,

    /// <summary>The thumbnail picture of the document.</summary>
    Thumbnails = 15,

    /// <summary>Revision and creation IDs, and revision information parts.</summary>
    RevisionAndCreationIds = 16,

    /// <summary>Slide masters that no layout used by a slide belongs to.</summary>
    UnusedMasters = 17,

    /// <summary>Slide layouts that no slide uses.</summary>
    UnusedLayouts = 18,

    /// <summary>Media parts that no element references.</summary>
    UnusedMedia = 19,

    /// <summary>Sensitivity labels.</summary>
    SensitivityLabels = 20,

    /// <summary>
    /// The records of AI-generated content that <see cref="PowerSharp.Disclosure.AiContentMarking"/> writes (spec 40 section 4.9). The metadata of pictures and visible disclosures
    /// stay. This is the option that removes an <see cref="PowerSharp.Inspection.InspectionCategory.AiContentWithoutDisclosure"/> finding by deleting the records that raise it; adding
    /// the missing disclosure is the other remedy, is not a sanitize operation and is the one to prefer where such content has to be marked.
    /// </summary>
    AiGenerationRecords = 21,

    /// <summary>Redaction of personal data (e-mail addresses, phone numbers, card numbers, IBANs, IP addresses and custom patterns) in all text.</summary>
    PiiRedaction = 22,

    /// <summary>
    /// The embedded objects that hold a program, a script or a shortcut (rule PSL4031), and no other object. <see cref="EmbeddedObjects"/> removes these too.
    /// </summary>
    OleExecutables = 23,

    /// <summary>
    /// The hyperlinks that run a script or a program or open a local file (rule PSL4033) and those whose text shows another domain (rule PSL4034). The text stays.
    /// </summary>
    UnsafeLinks = 24,

    /// <summary>
    /// The operation log (<see cref="Presentation.OperationLog"/>): the part of the package and the entries in memory. The recording goes on with the next batch of operations;
    /// a batch that removes the log is not in the new one. <see cref="PiiRedaction"/> removes the log too.
    /// </summary>
    OperationLog = 25,
}
