// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Progress;
using PowerSharp.Security;

namespace PowerSharp.Import.Pdf;

/// <summary>The options of the import of PDF pages (spec 31 section 3.4).</summary>
public sealed record PdfImportOptions
{
    /// <summary>Gets the default options.</summary>
    public static PdfImportOptions Default { get; } = new();

    /// <summary>Gets what the pages become.</summary>
    public PdfImportMode Mode { get; init; } = PdfImportMode.Editable;

    /// <summary>Gets the pages to import; each becomes one slide, in this order.</summary>
    public PageSelection Pages { get; init; } = PageSelection.All;

    /// <summary>Gets the position of the first new slide, or <see langword="null"/> to add them at the end.</summary>
    public int? InsertAt { get; init; }

    /// <summary>Gets the layout of the new slides, or <see langword="null"/> for the blank layout of the first master, which is created when it is missing.</summary>
    public SlideLayout? Layout { get; init; }

    /// <summary>Gets how a page is fitted into the slide.</summary>
    public PageFit Fit { get; init; } = PageFit.Contain;

    /// <summary>
    /// Gets a value that tells whether the slides of the presentation get the size of the first selected page; <see langword="null"/> does this when the presentation has no
    /// slides.
    /// </summary>
    public bool? ResizeSlides { get; init; }

    /// <summary>Gets the box of a page that becomes the slide.</summary>
    public PdfPageBox PageBox { get; init; } = PdfPageBox.CropBox;

    /// <summary>Gets a value that tells whether a color that covers a whole page becomes the background of the slide.</summary>
    public bool DetectBackground { get; init; } = true;

    /// <summary>Gets what text becomes in the editable mode.</summary>
    public PdfTextMode TextMode { get; init; } = PdfTextMode.Editable;

    /// <summary>Gets what one text box holds.</summary>
    public TextGrouping TextGrouping { get; init; } = TextGrouping.Blocks;

    /// <summary>Gets what happens with text that the page does not show.</summary>
    public InvisibleTextPolicy InvisibleText { get; init; } = InvisibleTextPolicy.KeepTransparent;

    /// <summary>
    /// Gets a value that tells whether the structure of a tagged file gives the reading order, the paragraphs, lists, tables and alt texts. Tables also need
    /// <see cref="DetectTables"/>.
    /// </summary>
    public bool UseStructureTree { get; init; } = true;

    /// <summary>
    /// Gets a value that tells whether the title of a page, and its only other text, go into the title and the body placeholder of the slide. This needs a
    /// <see cref="Layout"/> with these placeholders.
    /// </summary>
    public bool SemanticPlaceholders { get; init; }

    /// <summary>Gets a value that tells whether text in a grid of lines, or in a table of the structure of the file, becomes a table.</summary>
    public bool DetectTables { get; init; }

    /// <summary>Gets a value that tells whether text in rows and columns without lines becomes a table.</summary>
    public bool DetectUnruledTables { get; init; }

    /// <summary>Gets a value that tells whether bullets and numbers in front of text become the bullets of its paragraphs.</summary>
    public bool DetectBullets { get; init; } = true;

    /// <summary>Gets a value that tells whether areas and lines that look the same become one shape.</summary>
    public bool MergePaths { get; init; } = true;

    /// <summary>Gets a value that tells whether the shapes of each form, a drawing that a file can use many times, become a group.</summary>
    public bool GroupFormXObjects { get; init; }

    /// <summary>Gets what the text over the picture of a page looks like in the mode <see cref="PdfImportMode.PictureWithText"/>.</summary>
    public PdfTextLayer TextLayer { get; init; } = PdfTextLayer.Transparent;

    /// <summary>Gets what becomes of links and other annotations.</summary>
    public PdfAnnotationPolicy Annotations { get; init; } = PdfAnnotationPolicy.LinksAndPrintableAppearances;

    /// <summary>Gets a value that tells whether sticky notes become comments with their replies.</summary>
    public bool NotesToComments { get; init; }

    /// <summary>Gets a value that tells whether the top items of the outline become sections.</summary>
    public bool OutlinesToSections { get; init; }

    /// <summary>Gets a value that tells whether a presentation without slides gets the title, author, subject, keywords and dates of the PDF file.</summary>
    public bool ImportDocumentInfo { get; init; } = true;

    /// <summary>Gets a value that tells whether tags on the new slides and shapes record the hash of the file, the page and the version of the importer.</summary>
    public bool RecordProvenance { get; init; }

    /// <summary>Gets the options of pictures of pages and of single marks.</summary>
    public PagePictureOptions Picture { get; init; } = new();

    /// <summary>Gets the most shapes of an editable slide. A page that needs more becomes a picture with its text, or loses the last shapes when there is no rasterizer.</summary>
    public int MaxShapesPerSlide { get; init; } = 5_000;

    /// <summary>Gets the user or owner password of an encrypted file. It appears in no diagnostic, exception or result. The caller disposes it.</summary>
    public SecretValue? Password { get; init; }

    /// <summary>Gets what happens when the permissions of an encrypted file deny the import.</summary>
    public PdfPermissionPolicy Permissions { get; init; } = PdfPermissionPolicy.Honor;

    /// <summary>
    /// Gets what makes the rasterizer that draws pages, and the marks that no shape can show; <see langword="null"/> for none, when the picture modes fail and the editable mode
    /// approximates such marks.
    /// </summary>
    /// <remarks>
    /// The function gets the blob store that holds the images of the pages, which is that of the presentation, and the rasterizer must read images from it. The import calls it
    /// once at most and disposes the rasterizer when it is disposable.
    /// </remarks>
    public Func<BlobStore, IRasterIslandRenderer>? Rasterizer { get; init; }

    /// <summary>
    /// Gets what recognizes the text of pages that have none and that images cover by at least a half, such as scans; <see langword="null"/> to leave them without text. It needs a
    /// <see cref="Rasterizer"/>. The text becomes invisible text of the page, so <see cref="InvisibleText"/> says what happens with it in the editable mode.
    /// </summary>
    /// <remarks>The import calls it for one page after the other and waits for it.</remarks>
    public ITextRecognizer? TextRecognizer { get; init; }

    /// <summary>Gets what compares each slide with its page for the report; <see langword="null"/> for no comparison. It needs a <see cref="Rasterizer"/>.</summary>
    public IImportFidelityProbe? FidelityProbe { get; init; }

    /// <summary>Gets the fonts that stand for fonts that are not embedded in the file.</summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>Gets the limits of the import.</summary>
    public PdfImportLimits Limits { get; init; } = PdfImportLimits.Default;

    /// <summary>Gets the diagnostics settings.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>Gets the receiver of the progress, which counts pages.</summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>Checks the options that do not depend on the file or the presentation. The import does this first.</summary>
    /// <exception cref="ArgumentException">An option has a value that it cannot have.</exception>
    public void Validate()
    {
        RequireDefined(Mode, nameof(Mode));
        ArgumentNullException.ThrowIfNull(Pages, nameof(Pages));
        if (InsertAt is { } position)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(position, nameof(InsertAt));
        }

        RequireDefined(Fit, nameof(Fit));
        RequireDefined(PageBox, nameof(PageBox));
        RequireDefined(TextMode, nameof(TextMode));
        RequireDefined(TextGrouping, nameof(TextGrouping));
        RequireDefined(InvisibleText, nameof(InvisibleText));
        RequireDefined(TextLayer, nameof(TextLayer));
        RequireDefined(Annotations, nameof(Annotations));
        ArgumentNullException.ThrowIfNull(Picture, nameof(Picture));
        Picture.Validate();
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxShapesPerSlide, 1, nameof(MaxShapesPerSlide));
        RequireDefined(Permissions, nameof(Permissions));
        ArgumentNullException.ThrowIfNull(Fonts, nameof(Fonts));
        Fonts.Validate();
        ArgumentNullException.ThrowIfNull(Limits, nameof(Limits));
        ArgumentNullException.ThrowIfNull(Diagnostics, nameof(Diagnostics));
    }

    /// <summary>Gets a text without the password.</summary>
    /// <returns>The mode and the pages.</returns>
    public override string ToString()
    {
        return $"PdfImportOptions {{ Mode = {Mode}, Pages = {Pages}{(Password is null ? string.Empty : ", Password = ***")} }}";
    }

    internal static void RequireDefined<T>(T value, string name)
        where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value is not a member of " + typeof(T).Name + ".");
        }
    }
}
