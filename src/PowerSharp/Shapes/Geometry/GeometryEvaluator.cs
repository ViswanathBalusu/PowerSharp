// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates geometry for a shape size (spec 09 sections 3.6 and 6.4, IR-SHP-007): the built-in guides from the size, then the
/// adjust values, then the guides, in definition order (FR-SHP-118 to FR-SHP-121), then the paths (FR-SHP-130 to FR-SHP-140).
/// </summary>
/// <remarks>
/// <para>
/// <b>Paths.</b> <see cref="Evaluate(ShapeGeometry, Length, Length, DiagnosticsReporter?, ResourceLimits?, CancellationToken)"/> evaluates the paths in shape-local EMU,
/// each scaled from its own coordinate space, with arcs converted to cubic Béziers by the rule of section 6.7, and computes their
/// tight bounds; a path with a coordinate that is not finite is dropped and reported as <c>PS0910</c> (see
/// <see cref="PathEvaluator"/> and <see cref="ArcConverter"/>).
/// </para>
/// <para>
/// <b>Order.</b> The built-ins are seeded from the width and height (<see cref="BuiltInGuides"/>). Each adjust value then takes the
/// declared value of the same name when the caller gives one (a <c>a:prstGeom/a:avLst</c> entry, FR-SHP-083; the last one wins when a
/// name is declared twice), else its own formula; declared values whose name the definition does not have are ignored. Then each
/// guide is computed from the slots before it. Values are IEEE doubles with no intermediate rounding (FR-SHP-118, through
/// <see cref="FormulaOperators"/>), so the result is the same on every platform.
/// </para>
/// <para>
/// <b>Custom geometry</b> (<see cref="CustomGeometry"/>) is compiled on first use into the same form as the preset tables
/// (<see cref="GuideProgram"/>, <see cref="GeometryBody"/>) and evaluated by the same code (FR-SHP-161).
/// </para>
/// <para>
/// <b>Invalid geometry.</b> A formula with an invalid reference evaluates to 0 and is reported as <c>PS0907</c>
/// (<c>InvalidGeometry</c>) with the arguments <c>guide</c>, <c>reference</c> and <c>reason</c>, once per
/// operation for each guide and reference; the other values are computed as usual (FR-SHP-120). A declared adjust value whose
/// formula refers to anything but a built-in guide is invalid in the same way (spec 09 SR-SHP-051). In custom geometry a path,
/// handle, connection site or text rectangle value with an unknown name is also 0 and reported, once for each name, with the
/// place as the argument <c>guide</c>. A definition with more formulas than the guide limit
/// (<see cref="GeometryEvaluationContext.MaxGuides"/>, spec 09 section 8) is not evaluated: every formula is 0,
/// <see cref="GuideValues.LimitExceeded"/> is set so that the caller produces empty geometry, and <c>PS0907</c> is reported
/// (FR-SHP-303). The same holds for custom geometry with more path commands than
/// <see cref="GeometryEvaluationContext.MaxPathCommands"/>, for custom geometry with more paths, connection sites or adjust handles than
/// <see cref="GeometryEvaluationContext.MaxPaths"/>, <see cref="GeometryEvaluationContext.MaxSites"/> or <see cref="GeometryEvaluationContext.MaxHandles"/>, and for custom geometry of which a limit kept a part out of the model
/// when it was read (<see cref="CustomGeometry.ExceedsLimit"/>). The limits are those of the <see cref="ResourceLimits"/> that the caller gives, else the defaults.
/// </para>
/// <para>
/// <b>Cancellation.</b> The evaluation looks at the caller's token when it starts, and then every 256 guides and every 256 path commands, and throws
/// <see cref="OperationCanceledException"/> (FR-SHP-300). Nothing is cached or kept from a cancelled evaluation.
/// </para>
/// <para>
/// <b>Values that are not finite.</b> A guide that overflows to an infinity, or a NaN that follows from one, is kept and flows into
/// the guides after it (see <see cref="FormulaOperators"/>); the path evaluation drops a path that ends up with such a value and
/// reports <c>PS0910</c> (FR-SHP-139).
/// </para>
/// <para>
/// <b>Memory.</b> <see cref="EvaluateGuides(GuideProgram, double, double, IReadOnlyList{GeometryGuide}?, in GeometryEvaluationContext)"/>
/// rents its slot buffer from <see cref="ArrayPool{T}.Shared"/> and returns it when the <see cref="GuideValues"/> are disposed; with
/// the compiled program cached per definition (<see cref="GuideProgram"/>) an evaluation without diagnostics allocates nothing
/// (NFR-SHP-003). Evaluation is pure and safe to run concurrently (NFR-SHP-008).
/// </para>
/// Evaluates <c>a:avLst</c>, <c>a:gdLst</c> and <c>a:pathLst</c> of a geometry in the order that ECMA-376 Part 1, section 20.1.9 gives.
/// </remarks>
public static class GeometryEvaluator
{
    /// <summary>
    /// Evaluates geometry for a shape size: a pure function whose result callers may cache under the geometry and the size
    /// (spec 09 section 6.4).
    /// </summary>
    /// <param name="geometry">
    /// The geometry: a preset or custom geometry, evaluated the same way (FR-SHP-161). A preset with
    /// <see cref="PresetShape.Unknown"/> evaluates as <c>rect</c> (FR-SHP-087).
    /// </param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="diagnostics">
    /// Where <c>PS0907</c> (invalid geometry) and <c>PS0910</c> (a path dropped because a coordinate is not finite) go, or
    /// <see langword="null"/> to report nothing.
    /// </param>
    /// <param name="limits">
    /// The limits the geometry is checked against (<see cref="ResourceLimits.MaxGeometryGuides"/>, <see cref="ResourceLimits.MaxGeometryPathCommands"/>,
    /// <see cref="ResourceLimits.MaxGeometryPaths"/>, <see cref="ResourceLimits.MaxGeometryConnectionSites"/> and <see cref="ResourceLimits.MaxGeometryHandles"/>), or <see langword="null"/> for the defaults of <see cref="ResourceLimits"/>.
    /// </param>
    /// <param name="cancellationToken">A token that stops the evaluation.</param>
    /// <returns>
    /// The evaluated paths, their bounds, the value of every guide, and the connection sites, adjust handles and text rectangle
    /// (FR-SHP-135 to FR-SHP-137), in one immutable result. Custom geometry over a geometry limit gives no paths, sites and handles,
    /// and the whole shape as the text rectangle (FR-SHP-303).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static EvaluatedGeometry Evaluate(
        ShapeGeometry geometry,
        Length width,
        Length height,
        DiagnosticsReporter? diagnostics = null,
        ResourceLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        return EvaluateGeometry(geometry, width, height, new GeometryEvaluationContext(diagnostics, limits: limits, cancellation: cancellationToken));
    }

    /// <summary>Evaluates geometry as <see cref="Evaluate"/> does, with the location, element reference and limits of a context.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="context">Where diagnostics go and the limits.</param>
    /// <returns>The evaluated geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    internal static EvaluatedGeometry EvaluateGeometry(ShapeGeometry geometry, Length width, Length height, in GeometryEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        context.Cancellation.ThrowIfCancellationRequested();
        return geometry switch
        {
            PresetGeometry preset => EvaluatePreset(preset, width.Emu, height.Emu, context),
            CustomGeometry custom => EvaluateCustom(custom, width.Emu, height.Emu, context),
            _ => throw new ArgumentException("This kind of geometry cannot be evaluated.", nameof(geometry)),
        };
    }

    // A result does not hold the many guides of a large preset, which only its handles, connection sites and text rectangle need.
    private static EvaluatedGeometry EvaluatePreset(PresetGeometry preset, double width, double height, in GeometryEvaluationContext context)
    {
        const int MaxHeld = 32;
        var program = GuideProgram.ForPreset(preset.Preset);
        var body = GeometryBody.ForPreset(preset.Preset);
        if (program.SlotCount <= MaxHeld || program.FormulaCount > context.MaxGuides)
        {
            return EvaluateDefinition(program, body, width, height, preset.Adjustments, context);
        }

        double[] rented = ArrayPool<double>.Shared.Rent(program.SlotCount);
        try
        {
            Span<double> slots = rented.AsSpan(0, program.SlotCount);
            slots.Clear();
            _ = EvaluateGuides(program, slots, width, height, preset.Adjustments, context);
            ReportIssues(body, context);
            EvaluatedPath[] paths = PathEvaluator.Evaluate(body, slots, width, height, context, out EvaluatedRect bounds);
            return new EvaluatedGeometry(program, body, preset.Adjustments, width, height, paths, bounds);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(rented);
        }
    }

    // Custom geometry goes through the pipeline of the presets (FR-SHP-161) once it is known to be within the limits (FR-SHP-303).
    private static EvaluatedGeometry EvaluateCustom(CustomGeometry geometry, double width, double height, in GeometryEvaluationContext context)
    {
        var program = GuideProgram.ForCustom(geometry.AdjustValues, geometry.Guides);
        if (ReportExceededLimit(geometry, context))
        {
            double[] slots = new double[program.SlotCount];
            BuiltInGuides.Seed(slots, width, height);
            return new EvaluatedGeometry(program, null, slots, width, height, [], EvaluatedRect.Empty);
        }

        return EvaluateDefinition(program, CustomGeometryCompiler.Compile(geometry, program), width, height, null, context);
    }

    // Tells whether the geometry is over a limit and reports the first one.
    private static bool ReportExceededLimit(CustomGeometry geometry, in GeometryEvaluationContext context)
    {
        int formulas = geometry.AdjustValues.Count + geometry.Guides.Count;
        if (formulas > context.MaxGuides)
        {
            ReportLimit(formulas, context);
            return true;
        }

        long commands = CustomGeometryCompiler.CountCommands(geometry);
        if (commands > context.MaxPathCommands)
        {
            ReportLimit(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"the geometry has {commands} path commands, more than the limit of {context.MaxPathCommands}; it is evaluated as empty geometry"),
                "MaxGeometryPathCommands",
                context);
            return true;
        }

        if (geometry.Paths.Count > context.MaxPaths)
        {
            ReportCountLimit(geometry.Paths.Count, "paths", context.MaxPaths, "MaxGeometryPaths", context);
            return true;
        }

        if (geometry.ConnectionSites.Count > context.MaxSites)
        {
            ReportCountLimit(geometry.ConnectionSites.Count, "connection sites", context.MaxSites, "MaxGeometryConnectionSites", context);
            return true;
        }

        if (geometry.Handles.Count > context.MaxHandles)
        {
            ReportCountLimit(geometry.Handles.Count, "adjust handles", context.MaxHandles, "MaxGeometryHandles", context);
            return true;
        }

        if (geometry.ExceedsLimit)
        {
            ReportLimit(
                "the file declares more guides, path commands, paths, connection sites or handles than the limits of the load allow; the geometry is evaluated as empty geometry",
                "MaxGeometryGuides, MaxGeometryPathCommands, MaxGeometryPaths, MaxGeometryConnectionSites, MaxGeometryHandles",
                context);
            return true;
        }

        return false;
    }

    /// <summary>Evaluates a compiled definition: its guides, then its paths and their bounds.</summary>
    /// <param name="program">The compiled adjust values and guides.</param>
    /// <param name="body">The compiled paths, handles, sites and text rectangle of the same definition.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="adjustValues">The declared adjust values that override the defaults by name, or <see langword="null"/> for none.</param>
    /// <param name="context">Where diagnostics go and the limits.</param>
    /// <returns>The evaluated geometry; empty when the definition exceeds the guide limit (FR-SHP-303).</returns>
    internal static EvaluatedGeometry EvaluateDefinition(
        GuideProgram program,
        GeometryBody body,
        double width,
        double height,
        IReadOnlyList<GeometryGuide>? adjustValues,
        in GeometryEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(body);
        double[] slots = new double[program.SlotCount];
        if (!EvaluateGuides(program, slots, width, height, adjustValues, context))
        {
            return new EvaluatedGeometry(program, null, slots, width, height, [], EvaluatedRect.Empty);
        }

        ReportIssues(body, context);
        EvaluatedPath[] paths = PathEvaluator.Evaluate(body, slots, width, height, context, out EvaluatedRect bounds);
        return new EvaluatedGeometry(program, body, slots, width, height, paths, bounds);
    }

    /// <summary>
    /// Evaluates a preset text warp for a text box size (spec 09 section 4.9, FR-SHP-150 to FR-SHP-152; ECMA-376 Part 1 section
    /// 20.1.9.19, <c>a:prstTxWarp</c>): the paths of its envelope, with the same pipeline as <see cref="Evaluate"/> and the same
    /// handling of adjust values as preset geometry.
    /// </summary>
    /// <param name="warp">The preset text warp. <see cref="PresetTextWarp.Unknown"/> and <see cref="PresetTextWarp.NoShape"/> have no envelope.</param>
    /// <param name="adjustments">
    /// The declared adjust values (<c>a:prstTxWarp/a:avLst</c>), which override the defaults by name, the last one when a name is
    /// declared twice; names the warp does not define are ignored, and values outside the limits of the handles are limited only
    /// by the warp's own <c>pin</c> guides (FR-SHP-083, FR-SHP-084).
    /// </param>
    /// <param name="width">The width of the text box.</param>
    /// <param name="height">The height of the text box.</param>
    /// <param name="diagnostics">
    /// Where <c>PS0907</c> (invalid geometry) and <c>PS0910</c> (a path dropped because a coordinate is not finite) go, or
    /// <see langword="null"/> to report nothing.
    /// </param>
    /// <param name="limits">The limits the warp is checked against, or <see langword="null"/> for the defaults of <see cref="ResourceLimits"/>.</param>
    /// <param name="cancellationToken">A token that stops the evaluation.</param>
    /// <returns>The envelope paths in text-box local EMU, their bounds and the value of every guide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustments"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="warp"/> is not a member of <see cref="PresetTextWarp"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static EvaluatedTextWarp EvaluateWarp(
        PresetTextWarp warp,
        IReadOnlyList<GeometryGuide> adjustments,
        Length width,
        Length height,
        DiagnosticsReporter? diagnostics = null,
        ResourceLimits? limits = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return TextWarpEvaluator.Evaluate(warp, adjustments, width.Emu, height.Emu, new GeometryEvaluationContext(diagnostics, limits: limits, cancellation: cancellationToken));
    }

    /// <summary>
    /// Evaluates the guides of a program into a pooled buffer; dispose the result to return the buffer.
    /// </summary>
    /// <param name="program">The compiled definition.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="adjustValues">The declared adjust values that override the defaults by name, or <see langword="null"/> for none.</param>
    /// <param name="context">Where diagnostics go and the limits.</param>
    /// <returns>The values of every slot of the program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="program"/> is <see langword="null"/>.</exception>
    internal static GuideValues EvaluateGuides(
        GuideProgram program,
        double width,
        double height,
        IReadOnlyList<GeometryGuide>? adjustValues,
        in GeometryEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(program);
        double[] buffer = ArrayPool<double>.Shared.Rent(program.SlotCount);
        try
        {
            bool complete = EvaluateGuides(program, buffer.AsSpan(0, program.SlotCount), width, height, adjustValues, context);
            return new GuideValues(program, buffer, limitExceeded: !complete);
        }
        catch
        {
            ArrayPool<double>.Shared.Return(buffer);
            throw;
        }
    }

    /// <summary>Evaluates the guides of a program into caller-provided slots.</summary>
    /// <param name="program">The compiled definition.</param>
    /// <param name="slots">The slots to fill; at least <see cref="GuideProgram.SlotCount"/> long.</param>
    /// <param name="width">The width of the shape in EMU.</param>
    /// <param name="height">The height of the shape in EMU.</param>
    /// <param name="adjustValues">The declared adjust values that override the defaults by name, or <see langword="null"/> for none.</param>
    /// <param name="context">Where diagnostics go and the limits.</param>
    /// <returns><see langword="false"/> when the definition exceeds the guide limit and every formula was set to 0.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="program"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slots"/> is shorter than the program needs.</exception>
    internal static bool EvaluateGuides(
        GuideProgram program,
        Span<double> slots,
        double width,
        double height,
        IReadOnlyList<GeometryGuide>? adjustValues,
        in GeometryEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (slots.Length < program.SlotCount)
        {
            throw new ArgumentException("The span is shorter than the slots of the program.", nameof(slots));
        }

        BuiltInGuides.Seed(slots, width, height);
        int count = program.FormulaCount;
        if (count > context.MaxGuides)
        {
            slots.Slice(BuiltInGuides.Count, count).Clear();
            ReportLimit(count, context);
            return false;
        }

        ReportIssues(program, context);
        int adjustCount = program.AdjustCount;
        bool hasDeclared = adjustValues is { Count: > 0 };
        CancellationCheckpoint checkpoint = context.CreateCheckpoint();
        for (int i = 0; i < count; i++)
        {
            checkpoint.Tick();
            int declared = hasDeclared && i < adjustCount ? FindDeclared(adjustValues!, program.GetName(i)) : -1;
            slots[BuiltInGuides.Count + i] = declared < 0
                ? program.Execute(i, slots)
                : EvaluateDeclared(adjustValues![declared], slots, context);
        }

        return true;
    }

    /// <summary>Finds the last declared adjust value with a name.</summary>
    /// <param name="adjustValues">The declared adjust values.</param>
    /// <param name="name">The name.</param>
    /// <returns>Its position, or -1.</returns>
    internal static int FindDeclared(IReadOnlyList<GeometryGuide> adjustValues, string name)
    {
        for (int i = adjustValues.Count - 1; i >= 0; i--)
        {
            if (string.Equals(adjustValues[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Computes a declared adjust value, which sees the built-in guides only (SR-SHP-051); an invalid reference is 0 and reported.</summary>
    /// <param name="declared">The declared adjust value.</param>
    /// <param name="slots">The slots, with the built-ins seeded.</param>
    /// <param name="context">Where diagnostics go.</param>
    /// <returns>The value.</returns>
    internal static double EvaluateDeclared(GeometryGuide declared, ReadOnlySpan<double> slots, in GeometryEvaluationContext context)
    {
        GuideFormula formula = declared.Formula;
        if (!TryReadBuiltIn(formula.A, slots, out double x, out string? bad)
            || !TryReadBuiltIn(formula.B.GetValueOrDefault(), slots, out double y, out bad)
            || !TryReadBuiltIn(formula.C.GetValueOrDefault(), slots, out double z, out bad))
        {
            Report(context, declared.Name, bad ?? string.Empty, ReasonOf(GuideIssueKind.NotBuiltIn), "notBuiltIn");
            return 0.0;
        }

        return FormulaOperators.Evaluate(formula.Operator, x, y, z);
    }

    // An operand the operator does not take is the default value, the literal 0.
    private static bool TryReadBuiltIn(GeometryValue value, ReadOnlySpan<double> slots, out double result, [NotNullWhen(false)] out string? name)
    {
        name = value.GuideName;
        if (name is null)
        {
            result = value.Literal;
            return true;
        }

        if (BuiltInGuides.TryFind(name, out int slot))
        {
            result = slots[slot];
            name = null;
            return true;
        }

        result = 0.0;
        return false;
    }

    private static void ReportIssues(GuideProgram program, in GeometryEvaluationContext context)
    {
        ReadOnlySpan<GuideIssue> issues = program.Issues;
        if (issues.IsEmpty || context.Reporter is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.InvalidGeometry))
        {
            return;
        }

        foreach (GuideIssue issue in issues)
        {
            Report(context, program.GetName(issue.Formula), issue.Reference, ReasonOf(issue.Kind), KeyOf(issue.Kind));
        }
    }

    private static void ReportIssues(GeometryBody body, in GeometryEvaluationContext context)
    {
        foreach (BodyIssue issue in body.Issues)
        {
            (string reason, string key) = issue.Kind switch
            {
                BodyIssueKind.NotAnAdjustValue => ("the handle is bound to a name that is not an adjust value of the geometry; the coordinate is not bound", "binding"),
                BodyIssueKind.Missing => ("a path, command or handle of the geometry is missing; nothing is drawn for it", "missing"),
                _ => ("the name is neither a built-in guide nor defined in the geometry; it evaluates to 0", "unknownValue"),
            };
            Report(context, issue.Place, issue.Reference, reason, key);
        }
    }

    private static void ReportCountLimit(int count, string what, long limit, string limitName, in GeometryEvaluationContext context)
    {
        ReportLimit(
            string.Create(
                CultureInfo.InvariantCulture,
                $"the geometry has {count} {what}, more than the limit of {limit}; it is evaluated as empty geometry"),
            limitName,
            context);
    }

    private static void ReportLimit(int count, in GeometryEvaluationContext context)
    {
        ReportLimit(
            string.Create(
                CultureInfo.InvariantCulture,
                $"the geometry has {count} adjust values and guides, more than the limit of {context.MaxGuides}; it is evaluated as empty geometry"),
            "MaxGeometryGuides",
            context);
    }

    private static void ReportLimit(string reason, string limit, in GeometryEvaluationContext context)
    {
        if (context.Reporter is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.InvalidGeometry))
        {
            return;
        }

        reporter.Report(
            DiagnosticDescriptors.InvalidGeometry,
            context.Location,
            [new KeyValuePair<string, string>("guide", "(whole geometry)"), new KeyValuePair<string, string>("reference", limit), new KeyValuePair<string, string>("reason", reason)],
            deduplicationKey: string.Concat("PS0907:limit:", context.ElementRef),
            elementRef: context.ElementRef);
    }

    private static void Report(in GeometryEvaluationContext context, string guide, string reference, string reason, string key)
    {
        if (context.Reporter is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.InvalidGeometry))
        {
            return;
        }

        string guideText = MessageText.Sanitize(guide);
        string referenceText = MessageText.Sanitize(reference);
        reporter.Report(
            DiagnosticDescriptors.InvalidGeometry,
            context.Location,
            [
                new KeyValuePair<string, string>("guide", guideText),
                new KeyValuePair<string, string>("reference", referenceText),
                new KeyValuePair<string, string>("reason", reason),
            ],
            deduplicationKey: string.Concat("PS0907:", key, ":", context.ElementRef, ":", guideText, ":", referenceText),
            elementRef: context.ElementRef);
    }

    private static string ReasonOf(GuideIssueKind kind)
    {
        return kind switch
        {
            GuideIssueKind.SelfReference => "the guide refers to itself; it evaluates to 0",
            GuideIssueKind.ForwardReference => "the guide refers to a guide defined after it; it evaluates to 0",
            GuideIssueKind.NotBuiltIn => "an adjust value may refer to built-in guides only; it evaluates to 0",
            _ => "the guide refers to a name that is neither built in nor defined; it evaluates to 0",
        };
    }

    private static string KeyOf(GuideIssueKind kind)
    {
        return kind switch
        {
            GuideIssueKind.SelfReference => "self",
            GuideIssueKind.ForwardReference => "forward",
            GuideIssueKind.NotBuiltIn => "notBuiltIn",
            _ => "unknown",
        };
    }
}

/// <summary>
/// Where the diagnostics of a geometry evaluation go and the limits it observes. The default value reports nothing and uses the
/// default limits.
/// </summary>
internal readonly struct GeometryEvaluationContext
{
    /// <summary>The number of loop steps between two looks at the cancellation token.</summary>
    internal const int CheckInterval = 256;

    private static readonly long s_defaultMaxGuides = new ResourceLimits().MaxGeometryGuides;
    private static readonly long s_defaultMaxPathCommands = new ResourceLimits().MaxGeometryPathCommands;
    private static readonly long s_defaultMaxPaths = new ResourceLimits().MaxGeometryPaths;
    private static readonly long s_defaultMaxSites = new ResourceLimits().MaxGeometryConnectionSites;
    private static readonly long s_defaultMaxHandles = new ResourceLimits().MaxGeometryHandles;

    private readonly long _maxGuides;
    private readonly long _maxPathCommands;
    private readonly long _maxPaths;
    private readonly long _maxSites;
    private readonly long _maxHandles;

    /// <summary>Initializes a context.</summary>
    /// <param name="reporter">The reporter of the operation, or <see langword="null"/> to report nothing.</param>
    /// <param name="location">The part and position of the geometry, or <see langword="null"/>.</param>
    /// <param name="elementRef">The element reference of the shape (spec 38 section 4), or <see langword="null"/>.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellation">The token that stops the evaluation, or the default token for none.</param>
    internal GeometryEvaluationContext(
        DiagnosticsReporter? reporter,
        DiagnosticLocation? location = null,
        string? elementRef = null,
        ResourceLimits? limits = null,
        CancellationToken cancellation = default)
    {
        Reporter = reporter;
        Location = location;
        ElementRef = elementRef;
        Cancellation = cancellation;
        _maxGuides = limits?.MaxGeometryGuides ?? 0;
        _maxPathCommands = limits?.MaxGeometryPathCommands ?? 0;
        _maxPaths = limits?.MaxGeometryPaths ?? 0;
        _maxSites = limits?.MaxGeometryConnectionSites ?? 0;
        _maxHandles = limits?.MaxGeometryHandles ?? 0;
    }

    /// <summary>Gets the reporter, or <see langword="null"/>.</summary>
    internal DiagnosticsReporter? Reporter { get; }

    /// <summary>Gets the location the diagnostics name, or <see langword="null"/>.</summary>
    internal DiagnosticLocation? Location { get; }

    /// <summary>Gets the element reference the diagnostics carry, or <see langword="null"/>.</summary>
    internal string? ElementRef { get; }

    /// <summary>Gets the token that stops the evaluation; the default token never does.</summary>
    internal CancellationToken Cancellation { get; }

    /// <summary>Gets the most adjust values and guides one geometry may define (<see cref="ResourceLimits.MaxGeometryGuides"/>).</summary>
    internal long MaxGuides => _maxGuides > 0 ? _maxGuides : s_defaultMaxGuides;

    /// <summary>Gets the most path commands one custom geometry may have, all paths together (<see cref="ResourceLimits.MaxGeometryPathCommands"/>).</summary>
    internal long MaxPathCommands => _maxPathCommands > 0 ? _maxPathCommands : s_defaultMaxPathCommands;

    /// <summary>Gets the most paths one custom geometry may have (<see cref="ResourceLimits.MaxGeometryPaths"/>).</summary>
    internal long MaxPaths => _maxPaths > 0 ? _maxPaths : s_defaultMaxPaths;

    /// <summary>Gets the most connection sites one custom geometry may have (<see cref="ResourceLimits.MaxGeometryConnectionSites"/>).</summary>
    internal long MaxSites => _maxSites > 0 ? _maxSites : s_defaultMaxSites;

    /// <summary>Gets the most adjust handles one custom geometry may have (<see cref="ResourceLimits.MaxGeometryHandles"/>).</summary>
    internal long MaxHandles => _maxHandles > 0 ? _maxHandles : s_defaultMaxHandles;

    /// <summary>Creates the amortized check of the token for a loop of the evaluation (every 256th call looks at the token).</summary>
    /// <returns>The checkpoint.</returns>
    internal CancellationCheckpoint CreateCheckpoint()
    {
        return new CancellationCheckpoint(Cancellation, CheckInterval);
    }
}

/// <summary>
/// The values of every slot of an evaluated guide program, in a buffer rented from <see cref="ArrayPool{T}.Shared"/>. Dispose it
/// once to return the buffer, and do not copy it.
/// </summary>
internal ref struct GuideValues
{
    private double[]? _buffer;

    internal GuideValues(GuideProgram program, double[] buffer, bool limitExceeded)
    {
        Program = program;
        _buffer = buffer;
        LimitExceeded = limitExceeded;
    }

    /// <summary>Gets the program the values belong to.</summary>
    internal readonly GuideProgram Program { get; }

    /// <summary>Gets a value indicating whether the definition exceeded the guide limit, so that it evaluates as empty geometry.</summary>
    internal readonly bool LimitExceeded { get; }

    /// <summary>Gets the values, one per slot (see <see cref="GuideProgram"/>).</summary>
    /// <exception cref="ObjectDisposedException">The values were disposed.</exception>
    internal readonly ReadOnlySpan<double> Slots
    {
        get
        {
            ObjectDisposedException.ThrowIf(_buffer is null, typeof(GuideValues));
            return _buffer.AsSpan(0, Program.SlotCount);
        }
    }

    /// <summary>Gets the value of a slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The value.</returns>
    internal readonly double this[int slot] => Slots[slot];

    /// <summary>Gets the value a name has in the final scope: the last definition of the name, else the built-in guide.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value, or 0 when the name is not defined.</param>
    /// <returns><see langword="true"/> when the name is defined or built in.</returns>
    internal readonly bool TryGetGuide(ReadOnlySpan<char> name, out double value)
    {
        if (Program.TryGetSlot(name, out int slot))
        {
            value = Slots[slot];
            return true;
        }

        value = 0.0;
        return false;
    }

    /// <summary>Returns the buffer to the pool; later calls do nothing.</summary>
    internal void Dispose()
    {
        double[]? buffer = _buffer;
        _buffer = null;
        if (buffer is not null)
        {
            ArrayPool<double>.Shared.Return(buffer);
        }
    }
}
