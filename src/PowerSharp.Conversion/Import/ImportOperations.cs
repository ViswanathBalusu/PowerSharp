// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Import.Html.Operations;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Operations;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Conversion;

/// <summary>
/// The import operations for a host (FR-AIS-104, spec 31 section 12.3). The core library does not depend on the packages that read PDF and HTML, so <see cref="OperationRegistry.Core"/> lacks
/// <c>importPdfPages</c>, <c>importHtml</c> and <c>importHtmlSlides</c>; the registry of this class has them.
/// </summary>
/// <example>
/// <code>
/// using var session = new PresentationSession(new PresentationSessionOptions { Operations = ImportOperations.Registry });
/// var tools = PowerSharpTools.Create(new ToolsetOptions { Session = session, IncludeEnhancementTools = true, PdfSourceReader = ImportOperations.DescribePdf });
/// </code>
/// </example>
public static class ImportOperations
{
    /// <summary>Gets the operations of the core library and those of the import packages. Pages of PDF files are drawn with the managed rasterizer.</summary>
    public static OperationRegistry Registry => LazyInitializer.EnsureInitialized(ref field, static () => AddTo(new OperationRegistryBuilder().AddCore()).Build());

    /// <summary>Adds the operations of the import packages to a registry that a host builds.</summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static OperationRegistryBuilder AddTo(OperationRegistryBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder
            .Add(HtmlImportOperationModule.Instance)
            .Add(PdfImportOperationModule.Create(static blobs => new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs))));
    }

    /// <summary>Describes a PDF file for the tool <c>describe_import_source</c>: the JSON of <see cref="PdfSourceInfo.ToJson"/>.</summary>
    /// <param name="pdf">The file, from the current position of the stream to its end. The stream is not closed.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The JSON. The text in it comes from the file and is not to be trusted.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The file is no PDF file that can be read, or it needs a password.</exception>
    /// <exception cref="OperationCanceledException">The reading was canceled.</exception>
    public static string DescribePdf(Stream pdf, CancellationToken cancellationToken)
    {
        return PdfImporter.Inspect(pdf, null, cancellationToken).ToJson();
    }
}
