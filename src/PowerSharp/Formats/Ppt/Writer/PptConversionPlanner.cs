// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// What the writer does with one planned loss of one element (spec 22 section 6.8 step 2, FR-PPT-351): the answer of
/// <see cref="PptConversionPlan.GetMapping"/>.
/// </summary>
internal enum PptMapping
{
    /// <summary>The element, or the feature of it, has no planned loss: it is written as the model holds it.</summary>
    Exact = 0,

    /// <summary>The feature is written as the loss says: the clamped, approximated, flattened, rasterized or linked value, or the note of an information-level loss.</summary>
    Approximate = 1,

    /// <summary>The feature is left out. This is the mapping of every dropped feature, and of every approximation under <see cref="ConversionLossPolicy.DropAndReport"/>.</summary>
    Omit = 2,
}

/// <summary>
/// One loss that the plan recorded for one element, with the mapping that the writer applies to it.
/// </summary>
/// <param name="Loss">
/// The loss as the plan records it, after the policy was applied: under <see cref="ConversionLossPolicy.DropAndReport"/> an approximation is a
/// <see cref="ConversionLossKind.Dropped"/> loss whose action is <c>omitted</c>. Its <see cref="ConversionLoss.Occurrences"/> is the number the rule gave.
/// </param>
/// <param name="Mapping">What the writer does with the feature: <see cref="PptMapping.Approximate"/> or <see cref="PptMapping.Omit"/>.</param>
internal sealed record PptElementLoss(ConversionLoss Loss, PptMapping Mapping);

/// <summary>
/// One rule of the conversion plan (spec 22 section 4.16): it looks at one element of the model and tells the recorder which of its values PPT
/// cannot hold exactly. The rules of text, effects, fills, lines, geometry, graphic frames and structure (T22.22.03 to T22.22.06) implement this
/// interface and are listed in <see cref="PptConversionPlanner.Default"/>.
/// </summary>
/// <remarks>
/// A rule reads the model and never changes it, never writes output and never reaches outside the recorder. The planner calls every rule for the
/// deck, every page and every shape; a rule ignores the elements it does not know.
/// </remarks>
internal interface IPptLossRule
{
    /// <summary>Plans one element.</summary>
    /// <param name="element">The element: the <see cref="Presentation"/>, a page (<see cref="SlideBase"/>) or a <see cref="Shape"/>.</param>
    /// <param name="recorder">Receives the losses of the element; <see cref="PptLossRecorder.Element"/> is <paramref name="element"/>.</param>
    void Plan(object element, PptLossRecorder recorder);
}

/// <summary>
/// Receives the losses that the rules find while the planner walks the model, applies the loss policy to them (FR-PPT-351), and builds the report
/// and the per-element mappings from them. One recorder serves one plan and one thread.
/// </summary>
internal sealed class PptLossRecorder
{
    private readonly ConversionReportBuilder _builder = new();
    private readonly Dictionary<object, List<PptElementLoss>> _byElement = new(ReferenceEqualityComparer.Instance);
    private object? _element;
    private ElementRef? _reference;
    private bool _referenceKnown;
    private PptPlanFailure? _failure;

    internal PptLossRecorder(Presentation presentation, PptSaveOptions options, DocumentFormat targetFormat, FrameForms? forms = null)
    {
        Forms = forms ?? new FrameForms(presentation, null, options.LossPolicy, CancellationToken.None);
        Presentation = presentation;
        Options = options;
        TargetFormat = targetFormat;
    }

    /// <summary>Gets the presentation that is planned.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the save options of the plan.</summary>
    public PptSaveOptions Options { get; }

    /// <summary>Gets the PPT format that the plan is for.</summary>
    public DocumentFormat TargetFormat { get; }

    /// <summary>Gets the element that the rules are looking at.</summary>
    /// <exception cref="InvalidOperationException">The planner has not started an element.</exception>
    public object Element => _element ?? throw new InvalidOperationException("The planner has not started an element.");

    /// <summary>
    /// Gets the canonical ref of <see cref="Element"/>, or <see langword="null"/> when the element has none (a node that no step resolver
    /// addresses yet). The ref is built when the first loss of the element needs it.
    /// </summary>
    public ElementRef? Reference
    {
        get
        {
            if (!_referenceKnown)
            {
                _reference = ElementRef.TryOf(Element, out ElementRef? reference) ? reference : null;
                _referenceKnown = true;
            }

            return _reference;
        }
    }

    /// <summary>Gets what stands for the shapes that the format has no records for.</summary>
    internal FrameForms Forms { get; }

    /// <summary>Tells whether the options ask to leave out a feature of an element that can only be approximated.</summary>
    /// <param name="element">The element.</param>
    /// <param name="feature">The feature key.</param>
    /// <returns><see langword="true"/> when the writers have to leave it out.</returns>
    internal bool IsOmitted(object element, string feature)
    {
        return Options.LossPolicy == ConversionLossPolicy.DropAndReport && _byElement.TryGetValue(element, out List<PptElementLoss>? losses)
            && losses.Exists(loss => loss.Mapping == PptMapping.Omit && string.Equals(loss.Loss.Feature, feature, StringComparison.Ordinal));
    }

    internal int Count => _builder.Count;

    internal void Begin(object element)
    {
        _element = element;
        _reference = null;
        _referenceKnown = false;
    }

    /// <summary>
    /// Records one loss of the current element. The policy decides what it becomes: with <see cref="ConversionLossPolicy.ApproximateAndReport"/>
    /// the loss is recorded as given; with <see cref="ConversionLossPolicy.DropAndReport"/> a loss that stands for an approximation (kind
    /// approximated, flattened, rasterized or linked, severity above <see cref="LossSeverity.Info"/>) is recorded as dropped with the action
    /// <c>omitted</c>; with <see cref="ConversionLossPolicy.Fail"/> the loss is recorded as given and the first one above
    /// <see cref="LossSeverity.Info"/> makes the save fail.
    /// </summary>
    /// <param name="code">The diagnostic code of the loss, for example <c>PS2241</c>.</param>
    /// <param name="kind">How the value is changed when it is written.</param>
    /// <param name="severity">How much the change matters.</param>
    /// <param name="feature">The stable feature key, for example <c>effect.glow</c>.</param>
    /// <param name="action">What is written instead, as one short English phrase.</param>
    /// <param name="occurrences">How many elements, runs or values the call stands for; at least 1.</param>
    /// <exception cref="ArgumentException">The code or the feature is not valid for a loss.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A kind or severity is not defined, or <paramref name="occurrences"/> is below 1.</exception>
    /// <returns>How the element is written.</returns>
    public PptMapping Report(string code, ConversionLossKind kind, LossSeverity severity, string feature, string action, int occurrences = 1)
    {
        object element = Element;
        ConversionLossKind plannedKind = kind;
        string plannedAction = action;
        PptMapping mapping;
        if (kind == ConversionLossKind.Dropped)
        {
            mapping = PptMapping.Omit;
        }
        else if (Options.LossPolicy == ConversionLossPolicy.DropAndReport && IsApproximation(kind, severity))
        {
            mapping = PptMapping.Omit;
            plannedKind = ConversionLossKind.Dropped;
            plannedAction = "omitted";
        }
        else
        {
            mapping = PptMapping.Approximate;
        }

        var loss = new ConversionLoss(code, plannedKind, severity, feature, Reference, occurrences, plannedAction);
        _builder.Add(loss);
        if (!_byElement.TryGetValue(element, out List<PptElementLoss>? list))
        {
            list = [];
            _byElement.Add(element, list);
        }

        list.Add(new PptElementLoss(loss, mapping));
        if (_failure is null && Options.LossPolicy == ConversionLossPolicy.Fail && severity > LossSeverity.Info)
        {
            _failure = new PptPlanFailure(loss, loss.Target);
        }

        return mapping;
    }

    internal ConversionReport BuildReport(DocumentFormat sourceFormat)
    {
        return _builder.Build(sourceFormat, TargetFormat);
    }

    internal PptPlanFailure? Failure => _failure;

    internal Dictionary<object, List<PptElementLoss>> Elements => _byElement;

    // A loss of an approximating kind that changes how the target looks or behaves. Clamped is not one: a value outside the binary range
    // cannot be left out, it has to be written as the nearest value, and information-level losses only note how a value was written.
    private static bool IsApproximation(ConversionLossKind kind, LossSeverity severity)
    {
        return severity > LossSeverity.Info
            && kind is ConversionLossKind.Approximated or ConversionLossKind.Flattened or ConversionLossKind.Rasterized or ConversionLossKind.Linked;
    }
}

/// <summary>The first planned loss that a <see cref="ConversionLossPolicy.Fail"/> save refuses to write.</summary>
/// <param name="Loss">The loss.</param>
/// <param name="Target">The element that the loss is first found on, or <see langword="null"/> when it has no ref.</param>
internal sealed record PptPlanFailure(ConversionLoss Loss, ElementRef? Target);

/// <summary>
/// The result of planning a conversion to PPT (spec 22 section 6.8 step 2, FR-PPT-351): the report, and for every element with a loss the losses
/// and the mapping the writer applies to each. The plan is immutable and reads nothing from the presentation after it was built.
/// </summary>
internal sealed class PptConversionPlan
{
    private static readonly ReadOnlyCollection<PptElementLoss> s_none = new([]);

    private readonly Dictionary<object, ReadOnlyCollection<PptElementLoss>> _byElement;

    internal PptConversionPlan(
        DocumentFormat targetFormat,
        ConversionLossPolicy policy,
        long modelVersion,
        int elementCount,
        ConversionReport report,
        Dictionary<object, List<PptElementLoss>> elements,
        PptPlanFailure? failure)
    {
        TargetFormat = targetFormat;
        Policy = policy;
        ModelVersion = modelVersion;
        ElementCount = elementCount;
        Report = report;
        Failure = failure;
        _byElement = new Dictionary<object, ReadOnlyCollection<PptElementLoss>>(elements.Count, ReferenceEqualityComparer.Instance);
        foreach (KeyValuePair<object, List<PptElementLoss>> pair in elements)
        {
            _byElement.Add(pair.Key, pair.Value.AsReadOnly());
        }
    }

    /// <summary>Gets the PPT format that the plan is for.</summary>
    public DocumentFormat TargetFormat { get; }

    /// <summary>Gets the loss policy that the plan applied.</summary>
    public ConversionLossPolicy Policy { get; }

    /// <summary>Gets the version of the presentation when the plan was made (spec 01 section 3.2).</summary>
    public long ModelVersion { get; }

    /// <summary>Gets the number of elements that the planner visited: the deck, the pages and the shapes.</summary>
    public int ElementCount { get; }

    /// <summary>Gets the report that a save with the plan produces and that <see cref="PptConversion.Preview(Presentation, DocumentFormat, PptSaveOptions, CancellationToken)"/> returns.</summary>
    public ConversionReport Report { get; }

    /// <summary>
    /// Gets the first loss that a <see cref="ConversionLossPolicy.Fail"/> save refuses, in the order of the walk, or <see langword="null"/> when
    /// the policy is another one or nothing above <see cref="LossSeverity.Info"/> was planned.
    /// </summary>
    public PptPlanFailure? Failure { get; }

    /// <summary>Gets the losses before they are merged, those of one element after those of the other in the order of the walk, for the lint rules (FR-PPT-504).</summary>
    internal IReadOnlyList<ConversionLoss> ElementLosses { get; init; } = [];

    /// <summary>Gets the parts of the file that a save has to write; <see langword="null"/> for a preview and for a plan that failed.</summary>
    internal PptPackageParts? Parts { get; init; }

    /// <summary>Gets the loaded file when the save writes it again byte for byte (<see cref="BinarySignaturePolicy"/>), or <see langword="null"/>.</summary>
    internal IBlobSource? Unchanged { get; init; }

    /// <summary>Returns the losses that the plan recorded for an element, in the order the rules reported them.</summary>
    /// <param name="element">The element: the presentation, a page or a shape of the presentation that was planned.</param>
    /// <returns>The losses; empty for an element without any.</returns>
    public IReadOnlyList<PptElementLoss> GetLosses(object element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return _byElement.TryGetValue(element, out ReadOnlyCollection<PptElementLoss>? losses) ? losses : s_none;
    }

    /// <summary>Returns what the writer does with one feature of an element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="feature">The feature key of the loss, for example <c>effect.glow</c>.</param>
    /// <returns>
    /// <see cref="PptMapping.Exact"/> when the element has no loss with the feature; otherwise the mapping of the first one, or
    /// <see cref="PptMapping.Omit"/> when any loss of the feature omits it.
    /// </returns>
    public PptMapping GetMapping(object element, string feature)
    {
        ArgumentNullException.ThrowIfNull(feature);
        PptMapping result = PptMapping.Exact;
        foreach (PptElementLoss loss in GetLosses(element))
        {
            if (string.Equals(loss.Loss.Feature, feature, StringComparison.Ordinal) && loss.Mapping > result)
            {
                result = loss.Mapping;
            }
        }

        return result;
    }

    /// <summary>Returns whether the presentation still has the version that the plan was made for.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when no mutation happened since the plan was made.</returns>
    public bool IsCurrent(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return presentation.Version == ModelVersion;
    }

    /// <summary>
    /// Raises the failure of a <see cref="ConversionLossPolicy.Fail"/> plan (FR-PPT-351): <see cref="FeatureNotSupportedException"/> with the
    /// code of the first planned loss, the PPT format and the ref of the element. The failure is reported as an error first.
    /// </summary>
    /// <param name="reporter">The reporter of the save operation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">The plan has a failure. The exception carries the element ref under <see cref="PptConversionPlanner.ElementRefDataKey"/> and the target format under <see cref="PptErrors.FormatDataKey"/> in its <see cref="Exception.Data"/>.</exception>
    internal void ThrowIfFailed(DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (Failure is not { } failure)
        {
            return;
        }

        ConversionLoss loss = failure.Loss;
        var code = DiagnosticCode.Parse(loss.Code, CultureInfo.InvariantCulture);
        string target = failure.Target?.ToString() ?? "(no ref)";
        string message = "Saving as " + PptFormatDetection.GetExtension(TargetFormat) + " would lose '" + MessageText.Sanitize(loss.Feature)
            + "' (" + MessageText.Sanitize(loss.Action) + ") at " + target + ", and the loss policy is Fail.";
        var exception = new FeatureNotSupportedException(code, message);
        exception.Data[PptErrors.FormatDataKey] = TargetFormat.ToString();
        if (failure.Target is not null)
        {
            exception.Data[PptConversionPlanner.ElementRefDataKey] = target;
        }

        DiagnosticCategory category = CodeCatalog.TryGet(code, out CodeInfo? info) && info.Category is { } registered
            ? registered
            : DiagnosticCategory.DataLoss;
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Category = category,
                Message = message,
                ElementRef = failure.Target?.ToString(),
                Occurrences = loss.Occurrences,
            },
            exception);
    }
}

/// <summary>
/// Plans the conversion of a presentation to PPT before anything is written (spec 22 section 6.8 step 2, FR-PPT-351, IR-PPT-003): it walks the
/// model, lets the loss rules record each element's losses, applies the loss policy, and returns a <see cref="PptConversionPlan"/> with the
/// report and the mapping of every element.
/// </summary>
/// <remarks>
/// <para>
/// The walk visits the deck, then each slide master with its layouts, the notes master, the handout master and the slides in order, and for
/// every page its shapes depth-first in paint order. That is the order of the persist objects (FR-PPT-312), so the first planned loss is the same
/// in every run. The planner reads the model and never changes it, so planning does not change <see cref="Presentation.Version"/>.
/// </para>
/// <para>
/// The loss policy (FR-PPT-351) is applied while the losses are recorded, by <see cref="PptLossRecorder.Report"/>. <c>Fail</c> plans the whole
/// presentation, so that the collector and a preview can show every loss, and then refuses at the first loss above information level: the save
/// calls <see cref="PlanForSave"/> before it opens the first output stream, so a refused save has written nothing. The notes slides of the
/// slides join the walk when the model holds them (a <c>NotesSlide</c> is not a page of the presentation yet).
/// </para>
/// </remarks>
internal sealed class PptConversionPlanner
{
    /// <summary>The key of <see cref="Exception.Data"/> that holds the canonical ref of the element that a <c>Fail</c> save refused (<c>PowerSharp.ElementRef</c>).</summary>
    internal const string ElementRefDataKey = "PowerSharp.ElementRef";

    private readonly IReadOnlyList<IPptLossRule> _rules;
    private readonly bool _writes;

    /// <summary>Initializes a planner with the rules it applies.</summary>
    /// <param name="rules">The rules, called in this order for every element.</param>
    /// <param name="writes">Whether the plan writes the document in memory to find what only the writers know.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
    internal PptConversionPlanner(IReadOnlyList<IPptLossRule> rules, bool writes = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _writes = writes;
    }

    /// <summary>
    /// Gets the planner of the library, with the loss rules of E22: text (T22.22.03), fill, line and geometry (T22.22.04), graphic frames
    /// (T22.22.05) and structure (T22.22.06) add their rules to the list.
    /// </summary>
    internal static PptConversionPlanner Default { get; } = new([new TextLossRules(), new EffectLossRules(ModelFeatureSource.Instance), new FormattingLossRules(ModelFeatureSource.Instance), new StructureLossRules(), new GraphicFrameLossRules(), new TimingLossRules()], writes: true);

    /// <summary>Plans a conversion without delivering anything: the report is in the plan, and the presentation and the options are not changed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The save options; <see cref="PptSaveOptions.LossPolicy"/> decides what the losses become.</param>
    /// <param name="targetFormat">The PPT format: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>.</param>
    /// <param name="cancellationToken">Cancels the walk; it is checked once per page.</param>
    /// <returns>The plan. With the <c>Fail</c> policy it has a <see cref="PptConversionPlan.Failure"/> and is not thrown.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="targetFormat"/> is not a PPT format, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal PptConversionPlan Plan(Presentation presentation, PptSaveOptions options, DocumentFormat targetFormat, CancellationToken cancellationToken = default)
    {
        return Plan(presentation, options, targetFormat, null, null, cancellationToken);
    }

    /// <summary>Plans a save with all of its options.</summary>
    /// <param name="presentation">The presentation to save.</param>
    /// <param name="options">The options of the format.</param>
    /// <param name="targetFormat">Ppt, Pps or Pot.</param>
    /// <param name="save">The options of the save, which have the services and the slides, or <see langword="null"/> for none.</param>
    /// <param name="scope">The save that writes the parts of the plan, or <see langword="null"/> for a preview.</param>
    /// <param name="cancellationToken">Cancels the plan.</param>
    /// <returns>The plan.</returns>
    internal PptConversionPlan Plan(Presentation presentation, PptSaveOptions options, DocumentFormat targetFormat, SaveOptions? save, OperationScope? scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        if (!PptFormatDetection.IsPptFamily(targetFormat))
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The format {targetFormat} is not a PowerPoint 97-2003 binary format; the formats are Ppt, Pps and Pot."),
                nameof(targetFormat));
        }

        options.Validate();
        long version = presentation.Version;
        IReadOnlyList<Slide> slides = Select(presentation, save?.Slides);
        var forms = new FrameForms(presentation, save?.Layout, options.LossPolicy, cancellationToken);
        var recorder = new PptLossRecorder(presentation, options, targetFormat, forms);
        int elements = 0;
        if (_writes && BinarySignaturePolicy.FindUnchangedFile(presentation, (save ?? new SaveOptions()) with { Ppt = options }) is { } unchanged)
        {
            return new PptConversionPlan(targetFormat, options.LossPolicy, version, elements, recorder.BuildReport(presentation.SourceFormat ?? DocumentFormat.Unknown), recorder.Elements, null)
            {
                Unchanged = unchanged,
            };
        }

        VisitElement(presentation, recorder, ref elements);
        foreach (SlideMaster master in presentation.Masters)
        {
            VisitPage(master, recorder, ref elements, cancellationToken);
            foreach (SlideLayout layout in master.Layouts)
            {
                VisitPage(layout, recorder, ref elements, cancellationToken);
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            VisitPage(notesMaster, recorder, ref elements, cancellationToken);
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            VisitPage(handoutMaster, recorder, ref elements, cancellationToken);
        }

        foreach (Slide slide in slides)
        {
            VisitPage(slide, recorder, ref elements, cancellationToken);
            if (slide.Notes is { } notes)
            {
                VisitPage(notes, recorder, ref elements, cancellationToken);
            }
        }

        // What only the writers find is known when they have written: the document is made in memory, and a save that fails for a loss has written no byte (FR-PPT-351).
        PptPackageParts? parts = null;
        if (_writes && recorder.Failure is null)
        {
            using OperationScope? preview = scope is null
                ? new OperationScope(save?.Limits ?? ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: save?.TimeProvider, cancellation: cancellationToken)
                : null;
            var request = new PptWriteRequest(new PptWriteLosses((scope ?? preview!).Diagnostics, recorder), forms)
            {
                Slides = slides,
                Properties = save is null ? null : PropertyUpdatePolicy.Prepare(presentation, save),
                Encrypts = scope is not null,
                VbaSignature = scope is null ? null : save?.Vba.Signature,
            };
            parts = PptPresentationWriter.Write(presentation, options, scope ?? preview!, null, forms.Services, request);
        }

        ConversionReport report = recorder.BuildReport(presentation.SourceFormat ?? DocumentFormat.Unknown);
        return new PptConversionPlan(targetFormat, options.LossPolicy, version, elements, report, recorder.Elements, recorder.Failure)
        {
            Parts = scope is null ? null : parts,
            ElementLosses = [.. recorder.Elements.Values.SelectMany(static losses => losses).Select(static loss => loss.Loss)],
        };
    }

    /// <summary>
    /// Plans a save (FR-PPT-350, FR-PPT-351): plans, delivers the report to <see cref="PptSaveOptions.ReportCollector"/>, and then either raises
    /// the failure of the <c>Fail</c> policy or reports each loss to the diagnostics reporter once. The save calls this before it writes the first
    /// byte, so a failure leaves the output untouched.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The save options.</param>
    /// <param name="targetFormat">The PPT format.</param>
    /// <param name="scope">The operation scope of the save: its reporter receives the diagnostics and its token cancels the walk.</param>
    /// <param name="save">The options of the save, or <see langword="null"/> for the defaults.</param>
    /// <returns>The plan, for the writer to read the mapping of every element from.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="targetFormat"/> is not a PPT format, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="FeatureNotSupportedException">The policy is <see cref="ConversionLossPolicy.Fail"/> and the plan has a loss above information level (carrying its code, the PPT format and the ref of the element).</exception>
    /// <exception cref="InvalidOperationException">The caller wants no signature to be left out, and one would be.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal PptConversionPlan PlanForSave(Presentation presentation, PptSaveOptions options, DocumentFormat targetFormat, OperationScope scope, SaveOptions? save = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        PptConversionPlan plan = Plan(presentation, options, targetFormat, save, scope, scope.Cancellation);
        options.ReportCollector?.Deliver(plan.Report);
        plan.ThrowIfFailed(scope.Diagnostics);
        BinarySignaturePolicy.RequireKept(plan.Report, save ?? new SaveOptions());
        plan.Report.ReportDiagnostics(scope.Diagnostics);
        return plan;
    }

    private static IReadOnlyList<Slide> Select(Presentation presentation, IReadOnlyList<Slide>? requested)
    {
        if (requested is null)
        {
            return presentation.Slides;
        }

        var wanted = new HashSet<Slide>(requested, ReferenceEqualityComparer.Instance);
        var slides = new List<Slide>(wanted.Count);
        foreach (Slide slide in presentation.Slides)
        {
            if (wanted.Contains(slide))
            {
                slides.Add(slide);
            }
        }

        return slides.Count == wanted.Count
            ? slides
            : throw new ArgumentException("SaveOptions.Slides holds a slide that is not a slide of the presentation that is saved.", nameof(requested));
    }

    private void VisitPage(SlideBase page, PptLossRecorder recorder, ref int elements, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        VisitElement(page, recorder, ref elements);
        foreach (Shape shape in page.Shapes.Descendants())
        {
            VisitElement(shape, recorder, ref elements);
        }
    }

    private void VisitElement(object element, PptLossRecorder recorder, ref int elements)
    {
        elements++;
        recorder.Begin(element);
        for (int i = 0; i < _rules.Count; i++)
        {
            _rules[i].Plan(element, recorder);
        }
    }
}
