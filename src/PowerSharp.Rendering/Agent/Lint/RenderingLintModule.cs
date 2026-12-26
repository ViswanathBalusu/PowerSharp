// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// The lint rules that need layout (spec 38 section 7, FR-AIX-051, FR-AIX-160): PSL3820 to PSL3827 (overflow, off-slide, overlap, contrast,
/// minimum size, near-alignment, distortion and resolution) and, from the scenes that are drawn, PSL2401 to PSL2407 (spec 24 section 12.3). The module takes a layout measurement service and gives it to its rules, so
/// that what lint says comes from the engine that renders.
/// </summary>
/// <remarks>
/// <para>
/// Register the module with <see cref="LintRuleRegistryBuilder.Add"/> next to the core rules:
/// <c>new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(measurement)).Build()</c>. With a service, the module reports
/// <see cref="ProvidesLayout"/>, so the rules run. Without one (the default) its rules are still registered, so that the linter skips each
/// enabled rule with a note, <see cref="LintNoteKind.LayoutUnavailable"/>, that names the module and the service to give it, instead of the
/// rules being missing; the core package alone does not know these rules, and options that configure them are noted as not registered.
/// </para>
/// <para>The module is immutable and safe to use from several threads when the service is.</para>
/// </remarks>
public sealed class RenderingLintModule : ILintRuleModule
{
    /// <summary>The module name, <c>PowerSharp.Rendering</c>.</summary>
    public const string ModuleName = "PowerSharp.Rendering";

    private readonly ILintRule[] _rules;

    /// <summary>Creates the module.</summary>
    /// <param name="measurement">
    /// The layout measurement service that the rules use, or <see langword="null"/> (the default) for none; the rules are then skipped with a
    /// note.
    /// </param>
    public RenderingLintModule(ILayoutMeasurement? measurement = null)
        : this(measurement, CreateRules)
    {
    }

    /// <summary>Creates the module with the rules a factory makes; the tests use it with fake rules.</summary>
    /// <param name="measurement">The service, or <see langword="null"/> for none.</param>
    /// <param name="createRules">Makes the rules from the service the module gives them; it is called once, and with an unavailable service when there is none.</param>
    internal RenderingLintModule(ILayoutMeasurement? measurement, Func<ILayoutMeasurement, IReadOnlyList<ILintRule>> createRules)
    {
        ArgumentNullException.ThrowIfNull(createRules);
        Measurement = measurement;
        _rules = [.. createRules(measurement ?? UnavailableLayoutMeasurement.Instance)];
    }

    /// <inheritdoc/>
    public string Name => ModuleName;

    /// <inheritdoc/>
    public IReadOnlyList<ILintRule> Rules => _rules;

    /// <summary>Gets a value indicating whether the module was given a layout measurement service, which is when its rules run.</summary>
    public bool ProvidesLayout => Measurement is not null;

    /// <summary>Gets the layout measurement service of the rules, or <see langword="null"/> when the module has none.</summary>
    public ILayoutMeasurement? Measurement { get; }

    // The composition root of the layout rules: each rule task (T38.12.02 to T38.12.06) adds its rules here, constructed with the service.
    private static ILintRule[] CreateRules(ILayoutMeasurement measurement)
    {
        // The picture rules also run without a service, on the frames of the pictures.
        ILayoutMeasurement? drawn = measurement is UnavailableLayoutMeasurement ? null : measurement;
        return [.. SmartArt.SmartArtFitRules.All, .. Tables.TableLayoutRules.Create(), new UndecodableImageRule(), new NearDuplicateImageRule(), new PictureDistortionMeasure(drawn), new PictureResolutionMeasure(drawn), new WholeFontRule(),
            new FlashRule(), new OffSlideMotionRule(), new OverflowRule(measurement), new OffSlideRule(measurement), new TextOverlapRule(measurement), new ContrastRule(measurement), new SmallTextRule(measurement), new NearAlignmentRule(measurement), .. FontResolutionRules.Create(measurement), .. TextLayoutRules.Create(measurement), .. MathLayoutRules.Create(measurement), new PseudoLocalizedOverflowRule(measurement),
            .. Charts.ChartLayoutRules.Create(measurement),
            new OccludedElementRule(measurement), new EmptySlideRule(measurement), new BrokenSlideLinkRule(), new NotesOverflowRule(measurement), new HueOnlyDistinctionRule(measurement),
            new InvisibleInBlackWhiteRule(measurement), new RenderComplexityRule(measurement),
            new FontNotEmbeddableRule(measurement), new FlatteningRule(measurement), new ExcessResolutionRule()];
    }

    /// <summary>
    /// The service of a module that was given none. The linter does not run a rule that needs layout when no module provides it, so no rule
    /// ever calls it; if one does, it fails with a message that says what is missing.
    /// </summary>
    private sealed class UnavailableLayoutMeasurement : ILayoutMeasurement
    {
        internal static UnavailableLayoutMeasurement Instance { get; } = new();

        public SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("No layout measurement service was given to RenderingLintModule, so slides cannot be measured; pass one to its constructor.");
        }
    }
}
