// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Layouts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Pdf;

/// <summary>The settings of a PDF export (spec 27 section 3.4). The defaults give a PDF 1.7 file with one page for every slide that is not hidden.</summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. An export validates the options before it writes anything. A setting
/// that the chosen <see cref="Compliance"/> overrides, or that this version of the library cannot apply yet, is reported as <c>PS2702</c>
/// (info) in <see cref="ExportSummary.Diagnostics"/> of the result.
/// </remarks>
public sealed record PdfExportOptions
{
    /// <summary>Gets the PDF version and the standards that the file conforms to. The default is <see cref="PdfCompliance.Pdf17"/>.</summary>
    public PdfCompliance Compliance { get; init; } = PdfCompliance.Pdf17;

    /// <summary>Gets the slides. The default is <see cref="ExportPageSelection.All"/>: every slide that is not hidden.</summary>
    public ExportPageSelection Pages { get; init; } = ExportPageSelection.All;

    /// <summary>Gets what the pages show: slides, slides with notes or handouts. The default is <see cref="SlidePageLayout.Default"/>.</summary>
    public PageLayoutOptions Layout { get; init; } = SlidePageLayout.Default;

    /// <summary>
    /// Gets how slides are drawn, which is the same for every output format. Leave <see cref="RenderOptions.PageLayout"/> at its default and set
    /// <see cref="Layout"/>.
    /// </summary>
    public RenderOptions Rendering { get; init; } = new();

    /// <summary>Gets the frame around every slide page, or <see langword="null"/> (the default) for none.</summary>
    public SlideFrameStyle? SlideFrame { get; init; }

    /// <summary>
    /// Gets a value that tells whether a slide with animations gets a page for its state before the first click and one for its state after each click (FR-PDF-406). The default is <see langword="false"/>.
    /// The pages of a slide share its label and outline entry. In a tagged file only the last of them has structure, links and comments, and the others are artifacts. Notes pages and handouts show slides at rest.
    /// </summary>
    public bool PagePerBuildStep
    {
        get => ExpandBuildSteps is not null;
        init => ExpandBuildSteps = value ? BuildStepPages.Expand : null;
    }

    /// <summary>Gets the font settings.</summary>
    public PdfFontOptions Fonts { get; init; } = new();

    /// <summary>Gets the image settings.</summary>
    public PdfImageOptions Images { get; init; } = new();

    /// <summary>Gets the compression settings.</summary>
    public PdfCompressionOptions Compression { get; init; } = new();

    /// <summary>Gets the outline, link and viewer settings.</summary>
    public PdfNavigationOptions Navigation { get; init; } = new();

    /// <summary>Gets the document information.</summary>
    public PdfMetadataOptions Metadata { get; init; } = new();

    /// <summary>Gets the accessibility settings.</summary>
    public PdfAccessibilityOptions Accessibility { get; init; } = new();

    /// <summary>Gets what is embedded as files.</summary>
    public PdfAttachmentOptions Attachments { get; init; } = new();

    /// <summary>Gets the passwords and permissions, or <see langword="null"/> (the default) to write a file that is not encrypted.</summary>
    public PdfEncryptionOptions? Encryption { get; init; }

    /// <summary>Gets the PAdES signature, or <see langword="null"/> (the default) to write a file that is not signed.</summary>
    /// <remarks>A signed file is written to memory or a temporary file first, within the limits of the presentation's blob store, and copied to the output when it is complete.</remarks>
    public PdfSignatureOptions? Signature { get; init; }

    /// <summary>Gets the extension that can add files and metadata, or <see langword="null"/> (the default) for none.</summary>
    public IPdfExportExtension? Extension { get; init; }

    /// <summary>Gets the settings of the run: diagnostics, progress, parallelism and limits.</summary>
    public ExportRuntimeOptions Runtime { get; init; } = new();

    /// <summary>Gets what puts the pages of the steps in the place of each slide, or <see langword="null"/> when <see cref="PagePerBuildStep"/> is off.</summary>
    /// <remarks>
    /// The export reaches the code of the animations only through this member. A trimmed app that never sets <see cref="PagePerBuildStep"/> then leaves that code out, which is a large part of what
    /// the export would add to it (NFR-PDF-008).
    /// </remarks>
    internal Func<Presentation, IReadOnlyList<PageRef>, IReadOnlyList<PageRef>>? ExpandBuildSteps { get; private init; }

    /// <summary>Checks every value (IR-PDF-002). An export calls it before it writes anything.</summary>
    /// <exception cref="ArgumentException">A value is not allowed. <see cref="ArgumentException.ParamName"/> is the name of the property.</exception>
    public void Validate()
    {
        Compliance.Validate();
        PdfOptionChecks.NotNull(Pages, nameof(Pages));
        PdfOptionChecks.NotNull(Layout, nameof(Layout));
        PdfOptionChecks.NotNull(Rendering, nameof(Rendering));
        PdfOptionChecks.NotNull(Fonts, nameof(Fonts));
        PdfOptionChecks.NotNull(Images, nameof(Images));
        PdfOptionChecks.NotNull(Compression, nameof(Compression));
        PdfOptionChecks.NotNull(Navigation, nameof(Navigation));
        PdfOptionChecks.NotNull(Metadata, nameof(Metadata));
        PdfOptionChecks.NotNull(Accessibility, nameof(Accessibility));
        PdfOptionChecks.NotNull(Attachments, nameof(Attachments));
        PdfOptionChecks.NotNull(Runtime, nameof(Runtime));
        if (Rendering.PageLayout != SlidePageLayout.Default && Rendering.PageLayout != Layout)
        {
            throw new ArgumentException("The page layout of an export is set with PdfExportOptions.Layout, not with RenderOptions.PageLayout.", nameof(RenderOptions.PageLayout));
        }

        Fonts.Validate();
        Images.Validate();
        Compression.Validate();
        Navigation.Validate();
        Metadata.Validate();
        Encryption?.Validate();
        Signature?.Validate();
    }
}
