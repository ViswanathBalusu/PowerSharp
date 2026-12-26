// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Formats;

/// <summary>
/// The optional save-time layout services of one save, composed into <see cref="SaveOptions.Layout"/> (spec 01
/// section 3.2, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// Some saves need layout or rendering: autofit values, SmartArt drawings, chart and equation fallback pictures,
/// thumbnails, font subsetting and image processing. The document core only defines the interfaces; the
/// <c>PowerSharp.Rendering</c> package implements them and offers its set as <c>RenderingLayoutServices.Default</c>.
/// Every service is optional. A writer asks for the service it needs and gets <see langword="null"/> when it is
/// absent; it then keeps the declared values, marks the dependent cache stale and reports the diagnostic its chapter
/// names (IR-ARC-008).
/// </para>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. <see cref="None"/> has no service.
/// </para>
/// </remarks>
public sealed record LayoutServices
{
    private readonly AutofitRecompute _recomputeAutofit = AutofitRecompute.Dirty;

    /// <summary>Gets a set without any service. It is the default of <see cref="SaveOptions.Layout"/>.</summary>
    public static LayoutServices None { get; } = new();

    /// <summary>
    /// Gets the service that recomputes autofit values and extents of text bodies, or <see langword="null"/> when
    /// absent (spec 12 FR-LYT-265). Without it a save keeps the declared <c>normAutofit</c> values and shape extents.
    /// </summary>
    public ITextFitService? TextFit { get; init; }

    /// <summary>
    /// Gets the service that lays out tables, or <see langword="null"/> when absent (spec 13 FR-TBL-133). Without it a save keeps the declared
    /// row heights and frame extents and reports PS1306.
    /// </summary>
    public ITableFitService? TableFit { get; init; }

    /// <summary>
    /// Gets the service that lays out SmartArt diagrams, or <see langword="null"/> when absent (spec 18
    /// FR-SMA-150). Without it a save keeps the stored drawing and marks it stale.
    /// </summary>
    public ISmartArtLayoutService? SmartArt { get; init; }

    /// <summary>
    /// Gets the service that renders chart snapshots for fallback pictures, or <see langword="null"/> when absent
    /// (spec 17 FR-CHR-160). Without it a save keeps the existing fallback picture.
    /// </summary>
    public IChartSnapshotService? ChartSnapshot { get; init; }

    /// <summary>
    /// Gets the service that says how readable a chart is drawn, for <see cref="PowerSharp.Charts.ChartRecommendationOptions.Readability"/>, or <see langword="null"/> when absent (spec 17
    /// FR-CHR-201). A save does not use it.
    /// </summary>
    public PowerSharp.Charts.IChartReadabilityScorer? ChartReadability { get; init; }

    /// <summary>
    /// Gets the service that renders equation fallback pictures, or <see langword="null"/> when absent (spec 19).
    /// Without it a save keeps the existing picture of math that did not change and writes linear text for the rest.
    /// </summary>
    public IMathSnapshotService? MathSnapshot { get; init; }

    /// <summary>
    /// Gets the service that draws ink for formats without ink, or <see langword="null"/> when absent (spec 22 FR-PPT-366, spec 23 FR-ODP-414). Without it a save to PPT or ODP
    /// writes the picture that the file has of the ink, and leaves ink without one out.
    /// </summary>
    public IInkSnapshotService? InkSnapshot { get; init; }

    /// <summary>
    /// Gets the service that renders the slide thumbnail, or <see langword="null"/> when absent (spec 21
    /// IR-PPTX-005). Without it a PPTX save keeps its existing thumbnail behaviour.
    /// </summary>
    public IThumbnailService? Thumbnail { get; init; }

    /// <summary>
    /// Gets the service that embeds and subsets fonts, or <see langword="null"/> when absent (spec 12 section 6.4).
    /// Without it a save keeps the embedded fonts that were read and refuses those that were added since.
    /// </summary>
    public IFontEmbeddingService? FontEmbedding { get; init; }

    /// <summary>
    /// Gets the service that processes pictures, or <see langword="null"/> when absent (spec 14 section 3.3). It is
    /// <see langword="null"/> when <c>PowerSharp.Rendering</c> is not referenced.
    /// </summary>
    public IImageProcessingService? Images { get; init; }

    /// <summary>
    /// Gets the service that converts pictures to formats that every consumer reads, or <see langword="null"/> when absent (spec 14 section 6.5.8, FR-IMG-383).
    /// It is <see langword="null"/> when <c>PowerSharp.Rendering</c> is not referenced.
    /// </summary>
    public IImageTranscoder? ImageTranscoder { get; init; }

    /// <summary>
    /// Gets which text bodies <see cref="TextFit"/> recomputes at save (spec 12 FR-LYT-265). The default is
    /// <see cref="AutofitRecompute.Dirty"/>. The value has no effect without <see cref="TextFit"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The assigned value is not a defined <see cref="AutofitRecompute"/>.</exception>
    public AutofitRecompute RecomputeAutofit
    {
        get => _recomputeAutofit;
        init
        {
            RequireDefined(value);
            _recomputeAutofit = value;
        }
    }

    /// <summary>Checks the services.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="RecomputeAutofit"/> is not a defined <see cref="AutofitRecompute"/>; <see cref="ArgumentException.ParamName"/>
    /// is <c>RecomputeAutofit</c>.
    /// </exception>
    public void Validate()
    {
        RequireDefined(_recomputeAutofit);
    }

    private static void RequireDefined(AutofitRecompute value)
    {
        if (!Enum.IsDefined(value))
        {
            Invalid(
                nameof(RecomputeAutofit),
                FormattableString.Invariant($"The value {(int)value} is not a defined autofit recompute scope."));
        }
    }

    [DoesNotReturn]
    private static void Invalid(string propertyName, string message)
    {
        throw new ArgumentException(message, propertyName);
    }
}

/// <summary>Chooses which text bodies a save recomputes autofit for (<see cref="LayoutServices.RecomputeAutofit"/>).</summary>
public enum AutofitRecompute
{
    /// <summary>Only bodies that are layout-dirty, that is, edited since load or since the last fit (spec 11 FR-TXT-014).</summary>
    Dirty = 0,

    /// <summary>Every body that has autofit, whether it was edited or not.</summary>
    Always = 1,
}

/// <summary>
/// The save-time service that computes autofit for text bodies (spec 12 section 6.13, FR-LYT-265, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// <c>PowerSharp.Rendering</c> implements the interface (<c>RenderingLayoutServices.Default</c>). The service is the
/// only place that recomputes <c>normAutofit</c> values and <c>spAutoFit</c> extents (spec 11 FR-TXT-026); the text
/// model never does. Implementations are safe to call from several threads for different presentations and honour
/// the cancellation token.
/// </para>
/// <para>
/// Text owners are model nodes: the shape or table cell that owns the text body. Chapter 11 (E11) and chapter 12
/// (E12) may refine the parameter types when the text model exists; the two operations stay.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface ITextFitService
{
    /// <summary>
    /// Recomputes autofit of the text bodies of <paramref name="presentation"/> selected by <paramref name="scope"/>
    /// and writes the new <c>fontScale</c> and <c>lnSpcReduction</c> values or the new shape extents into the model
    /// (spec 12 FR-LYT-265). Bodies without autofit, and bodies outside the scope, are left untouched. The call does
    /// not count as an edit: it does not change <see cref="Presentation.Version"/>.
    /// </summary>
    /// <param name="presentation">The presentation to fit.</param>
    /// <param name="scope">Which bodies to recompute.</param>
    /// <param name="cancellationToken">A token that cancels the computation.</param>
    /// <returns>How many bodies were examined and how many received new values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken);

    /// <summary>
    /// Measures whether the text of one owner fits and what autofit would be needed, without changing the model
    /// (spec 12 section 6.13.1; used by HTML import, enhancements and <c>setAutofit</c>).
    /// </summary>
    /// <param name="textOwner">The model node that owns the text body, in a presentation.</param>
    /// <param name="cancellationToken">A token that cancels the measurement.</param>
    /// <returns>The measurement of the body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="textOwner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="textOwner"/> does not own a text body.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken);
}

/// <summary>The outcome of <see cref="ITextFitService.Apply"/>.</summary>
/// <param name="BodiesExamined">The number of text bodies that were in scope and have autofit.</param>
/// <param name="BodiesUpdated">The number of those bodies that received new values or extents. It is never above <paramref name="BodiesExamined"/>.</param>
public sealed record TextFitReport(int BodiesExamined, int BodiesUpdated);

/// <summary>The outcome of <see cref="ITextFitService.Measure"/>.</summary>
/// <param name="Overflows"><see langword="true"/> when the text does not fit at the declared sizes.</param>
/// <param name="FontScale">The font scale that makes the text fit, <see cref="Ratio.One"/> when it fits as declared.</param>
/// <param name="LineSpacingReduction">The line-spacing reduction that goes with <paramref name="FontScale"/>, <see cref="Ratio.Zero"/> when none is needed.</param>
/// <param name="RequiredHeight">The height of the text rectangle the text needs at the declared sizes, insets included.</param>
public sealed record TextFitMeasurement(bool Overflows, Ratio FontScale, Ratio LineSpacingReduction, Length RequiredHeight);

/// <summary>
/// The service that lays out tables: it gives the row heights that the content needs (spec 13 section 6.9, FR-TBL-008, FR-TBL-133, IR-ARC-008).
/// </summary>
/// <remarks>
/// <c>PowerSharp.Rendering</c> implements the interface (<c>RenderingLayoutServices.Default</c>). Implementations are safe to call from several threads
/// for different presentations and honour the cancellation token.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface ITableFitService
{
    /// <summary>
    /// Writes the heights of rows that their content makes higher, the widths of columns that are too narrow for their margins, and the extent of the
    /// frames into the model (FR-TBL-133). Tables outside the scope are left untouched. The call does not count as an edit: it does not change
    /// <see cref="Presentation.Version"/>.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="scope">Which tables to lay out; <see cref="AutofitRecompute.Dirty"/> selects those that changed since they were read or laid out.</param>
    /// <param name="cancellationToken">A token that cancels the layout.</param>
    /// <returns>How many tables were laid out and how many received new sizes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    TableFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken);

    /// <summary>Gets the place of a cell in its table; the model does not change.</summary>
    /// <param name="cell">The cell, in a table. A cell that a merged area covers has the place of the area.</param>
    /// <param name="cancellationToken">A token that cancels the layout.</param>
    /// <returns>The place.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="cell"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="cell"/> is not in a table.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    TableCellBounds Measure(TableCell cell, CancellationToken cancellationToken);
}

/// <summary>The outcome of <see cref="ITableFitService.Apply"/>.</summary>
/// <param name="TablesExamined">The number of tables that were laid out.</param>
/// <param name="TablesUpdated">The number of those tables that received new row heights, column widths or a new frame extent.</param>
public sealed record TableFitReport(int TablesExamined, int TablesUpdated);

/// <summary>
/// The save-time service that embeds and subsets fonts (spec 12 section 6.4, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// <c>PowerSharp.Rendering</c> implements the interface. Only a save to a format of the PPTX family asks for it.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IFontEmbeddingService
{
    /// <summary>
    /// Makes the data of the fonts that were added to the presentation cover the characters that it uses now (FR-LYT-394). A subset whose whole font is not
    /// known stays as it is and is reported with <c>PS1217</c> when characters of the text are missing in it.
    /// </summary>
    /// <param name="presentation">The presentation; its embedded fonts change when a subset is out of date.</param>
    /// <param name="reporter">The reporter of the save.</param>
    /// <param name="cancellationToken">A token that cancels the work between fonts.</param>
    /// <returns>The number of fonts that got new data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    int Refresh(Presentation presentation, DiagnosticsReporter reporter, CancellationToken cancellationToken);
}

/// <summary>
/// The save-time service that renders chart snapshots, for example the fallback picture of a chartEx chart or an
/// ODP chart (spec 17 section 3.3, IR-CHR-004, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// <c>PowerSharp.Rendering</c> implements the interface. The save asks for a picture when the fallback of an extended chart needs a new one (<see cref="PowerSharp.Charts.ChartSaveOptions.ExtendedFallback"/>).
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IChartSnapshotService
{
    /// <summary>Renders a chart as the picture that programs show that do not know the chart (spec 16 SR-CHM-013).</summary>
    /// <param name="frame">The frame of the chart, as it is saved. The service must not change it.</param>
    /// <param name="dotsPerInch">The resolution; a save asks for 192.</param>
    /// <param name="cancellationToken">Cancels the rendering.</param>
    /// <returns>The bytes of a PNG picture of the bounds of the frame, or an empty memory when the chart cannot be rendered; the save then keeps the fallback that was read, or writes a placeholder.</returns>
    ReadOnlyMemory<byte> RenderPicture(PowerSharp.Charts.ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken);
}

/// <summary>
/// The save-time service that renders equation fallback pictures (spec 19 FR-MTH-212, IR-ARC-008).
/// </summary>
/// <remarks>
/// <c>PowerSharp.Rendering</c> implements it.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IMathSnapshotService
{
    /// <summary>
    /// Renders a shape with math, with its fill, line and text, as the picture that programs without math support show in its place (spec 19 FR-MTH-212).
    /// </summary>
    /// <param name="shape">The shape, as it is saved. The service must not change it.</param>
    /// <param name="dotsPerInch">The resolution; a save asks for 192.</param>
    /// <param name="cancellationToken">Cancels the rendering.</param>
    /// <returns>The bytes of a PNG picture of the bounds of the shape with a transparent background, or an empty memory when the shape cannot be rendered; the save then writes linear text.</returns>
    ReadOnlyMemory<byte> RenderPicture(Shape shape, int dotsPerInch, CancellationToken cancellationToken);
}

/// <summary>The save-time service that draws ink as a picture for formats that have no ink (spec 22 FR-PPT-366, spec 23 FR-ODP-414, IR-ARC-008).</summary>
/// <remarks>
/// <c>PowerSharp.Rendering</c> implements it.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IInkSnapshotService
{
    /// <summary>Draws ink as it is in its own frame: without the rotation and the flips of the shape and of the groups around it, which the saved picture has too.</summary>
    /// <param name="ink">The ink, as it is saved. The service must not change it.</param>
    /// <param name="dotsPerInch">The resolution; a save asks for 192.</param>
    /// <param name="cancellationToken">Cancels the drawing.</param>
    /// <returns>The picture and its place, or <see langword="null"/> when the ink cannot be drawn; the save then leaves it out.</returns>
    InkSnapshot? RenderPicture(PowerSharp.Objects.InkShape ink, int dotsPerInch, CancellationToken cancellationToken);
}

/// <summary>The picture of ink that <see cref="IInkSnapshotService"/> draws.</summary>
/// <param name="Picture">The bytes of a PNG picture with a transparent background.</param>
/// <param name="Area">Where the picture is relative to the frame of the ink: the distances of its sides, negative ones outside. The frame goes through the points of the strokes, so a pen reaches beyond it.</param>
public sealed record InkSnapshot(ReadOnlyMemory<byte> Picture, RelativeRect Area);
