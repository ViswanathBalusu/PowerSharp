// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Disclosure;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>What the caller of <see cref="DeckLinter"/> changes about one rule (spec 38 FR-AIX-161); a member that is not set keeps the rule's own default.</summary>
public sealed record LintRuleSettings
{
    /// <summary>Gets whether the rule runs, or <see langword="null"/> (the default) for the default of the rule.</summary>
    public bool? Enabled { get; init; }

    /// <summary>Gets the severity of the rule's findings, or <see langword="null"/> (the default) for the severity of the code registry.</summary>
    public DiagnosticSeverity? Severity { get; init; }

    /// <summary>
    /// Gets the thresholds to override, by their names in <see cref="LintRuleDescriptor.Thresholds"/>; the others keep their defaults. The
    /// default is none.
    /// </summary>
    public IReadOnlyDictionary<string, double> Thresholds { get; init; } = ReadOnlyDictionary<string, double>.Empty;
}

/// <summary>
/// What <see cref="DeckLinter"/> checks and how strictly (spec 38 section 7, FR-AIX-161): which rules run, their severities and thresholds,
/// and the part of the deck that is checked.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression or with <see cref="WithRule"/>. The cancellation token of a run is a
/// method parameter, not an option.
/// </remarks>
public sealed record LintOptions : OptionsBase
{
    /// <summary>The default of <see cref="MaxFindingsPerRule"/>.</summary>
    public const int DefaultMaxFindingsPerRule = 1000;

    /// <summary>Gets the options of a call that passes none: every rule that is on by default, with its own severity and thresholds, over the whole deck.</summary>
    public static LintOptions Default { get; } = new();

    /// <summary>
    /// Gets the settings of single rules by code, for example <c>PSL3824</c>. The default is none. Settings of a rule that is not registered
    /// have no effect and are noted (<see cref="LintNoteKind.RuleNotRegistered"/>) unless they disable the rule.
    /// </summary>
    public IReadOnlyDictionary<string, LintRuleSettings> Rules { get; init; } = ReadOnlyDictionary<string, LintRuleSettings>.Empty;

    /// <summary>
    /// Gets a value that tells whether only the rules run whose settings in <see cref="Rules"/> have <see cref="LintRuleSettings.Enabled"/>
    /// set to <see langword="true"/>. The default is <see langword="false"/>: the others run when they are on by default.
    /// </summary>
    public bool OnlyEnabledRules { get; init; }

    /// <summary>
    /// Gets the parts of the deck to check, or <see langword="null"/> (the default) or an empty list for the whole deck. Only findings on
    /// one of these elements or inside it are reported: a slide includes its notes and a <c>section:</c> ref includes its slides, but
    /// <c>slide:257/shape:4</c> does not include findings about slide 257 itself. Text ranges are ignored. A ref that addresses nothing is
    /// noted (<see cref="LintNoteKind.ScopeNotFound"/>).
    /// </summary>
    public IReadOnlyList<ElementRef>? Scope { get; init; }

    /// <summary>
    /// Gets how many findings of one rule are kept, at least 1; further ones are counted in a note
    /// (<see cref="LintNoteKind.FindingsTruncated"/>). The default is <see cref="DefaultMaxFindingsPerRule"/>.
    /// </summary>
    public int MaxFindingsPerRule { get; init; } = DefaultMaxFindingsPerRule;

    /// <summary>
    /// Gets a value that tells whether PSL0501 asks the resolver of <see cref="Resources"/> for every linked resource. The default is
    /// <see langword="false"/>: lint calls no resolver (FR-DIA-313).
    /// </summary>
    public bool CheckExternalLinks { get; init; }

    /// <summary>
    /// Gets how linked resources are resolved and against which folder PSL0503 judges relative and <c>file:</c> targets
    /// (<see cref="ResourceResolutionOptions.BaseUri"/>). The default resolves nothing.
    /// </summary>
    public ResourceResolutionOptions Resources { get; init; } = new();

    /// <summary>Gets the limits of the run, of which <see cref="ResourceLimits.MaxDuration"/> bounds its time. The default is <see cref="ResourceLimits.Server"/>.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>Gets the diagnostics settings of the run, which receive the diagnostic of an exceeded limit. The default is <see cref="DiagnosticsOptions.Default"/>.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>Gets the clock that times <see cref="ResourceLimits.MaxDuration"/>. The default is <see cref="System.TimeProvider.System"/>.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Gets the brand kit of the brand rules PSL4001 to PSL4005, which report nothing without one (spec 40 FR-ENH-910).</summary>
    public BrandKit? BrandKit { get; init; }

    /// <summary>
    /// Gets the disclosure that slides with AI-generated content need. The default, <see cref="AiDisclosurePolicy.None"/>, turns rule PSL4020 off (spec 40 FR-ENH-914).
    /// </summary>
    public AiDisclosurePolicy AiDisclosure { get; init; }

    /// <summary>Gets the words that count as a visible disclosure, compared without case, and that the suggestion of PSL4020 adds. The default is <see cref="DisclosureOptions.DefaultText"/>.</summary>
    public string AiDisclosureText { get; init; } = DisclosureOptions.DefaultText;

    /// <summary>
    /// Gets the formats that the deck is going to be saved in, or <see langword="null"/> (the default) for none in particular. The rules PSL2201 to PSL2203 say what the deck
    /// loses in the formats of PowerPoint 97 to 2003 (<see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/>, <see cref="DocumentFormat.Pot"/>) among them, and PSL2301 to
    /// PSL2303 in the OpenDocument formats (<see cref="DocumentFormat.Odp"/>, <see cref="DocumentFormat.Otp"/>, <see cref="DocumentFormat.Fodp"/>). They report nothing without one and plan the save as the writer does, which takes about as long as the save.
    /// </summary>
    public IReadOnlyList<DocumentFormat>? TargetFormats { get; init; }

    /// <summary>
    /// Gets the export that the deck is checked for, or <see langword="null"/> (the default) for none: <c>export:&lt;format&gt;</c> with the name of a format of export requests, such as
    /// <c>export:svg</c>, and for PDF a compliance after another colon, such as <c>export:pdf:pdfa-2b</c> or <c>export:pdf:pdfua-1</c> (spec 27 section 12.5).
    /// </summary>
    /// <remarks>
    /// The rules of the export preflight (PSL27xx, PSL28xx, PSL29xx and PSL30xx) run only with a profile that names them, also when <see cref="OnlyEnabledRules"/> is set. With a profile that
    /// needs an accessible file (PDF/A of level a, PDF/UA, WTPDF), missing slide titles (PSL3801), missing alternative texts (PSL3810) and tables without a header row (PSL3812) are errors, unless
    /// <see cref="Rules"/> gives them another severity.
    /// </remarks>
    public string? Profile { get; init; }

    /// <summary>Gets what an export request says beyond the profile, or <see langword="null"/> for a run without a request.</summary>
    internal ExportLintSettings? Export { get; init; }

    /// <summary>Gets what the rules PSL3201 to PSL3206 on protection and labels ask for (FR-SEC-305).</summary>
    public SecurityLintOptions Security { get; init; } = new();

    /// <summary>Gets what the rules PSL3301 to PSL3305 on macros ask for (FR-VBA-204).</summary>
    public VbaLintOptions Vba { get; init; } = new();

    /// <summary>Returns these options with the settings of one rule replaced.</summary>
    /// <param name="ruleId">The code of the rule, for example <c>PSL3824</c>.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The changed copy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ruleId"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    public LintOptions WithRule(string ruleId, LintRuleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(ruleId);
        ArgumentNullException.ThrowIfNull(settings);
        return this with { Rules = new Dictionary<string, LintRuleSettings>(Rules, StringComparer.Ordinal) { [ruleId] = settings }.AsReadOnly() };
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="Rules"/> is <see langword="null"/>, has a key that is not a lint rule code, or settings that are <see langword="null"/> or hold
    /// an undefined severity; <see cref="Scope"/> contains <see langword="null"/>; <see cref="TargetFormats"/> has an undefined value; <see cref="Profile"/> is not a profile; <see cref="MaxFindingsPerRule"/> is below 1;
    /// <see cref="Security"/> or <see cref="Vba"/> is <see langword="null"/> or invalid; or <see cref="Limits"/>, <see cref="Diagnostics"/> or <see cref="TimeProvider"/> is <see langword="null"/> or invalid. The names and values of
    /// thresholds are checked by <see cref="DeckLinter"/>, which knows the rules.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(Rules, nameof(Rules));
        foreach ((string id, LintRuleSettings? settings) in Rules)
        {
            if (!LintRuleDescriptor.IsRuleId(id, out _))
            {
                ThrowInvalid(nameof(Rules), "The key '" + MessageText.Sanitize(id) + "' is not a lint rule code; use PSL and four digits, as in PSL3824.");
            }

            if (settings?.Thresholds is null)
            {
                ThrowInvalid(nameof(Rules), "The settings of " + id + " and their thresholds must not be null.");
            }

            if (settings.Severity is { } severity && !Enum.IsDefined(severity))
            {
                ThrowInvalid(nameof(Rules), FormattableString.Invariant($"The severity of {id} must be Info, Warning or Error, but is {(int)severity}."));
            }
        }

        foreach (ElementRef? item in Scope ?? [])
        {
            if (item is null)
            {
                ThrowInvalid(nameof(Scope), "The scope must not contain null.");
            }
        }

        foreach (DocumentFormat format in TargetFormats ?? [])
        {
            if (!Enum.IsDefined(format))
            {
                ThrowInvalid(nameof(TargetFormats), FormattableString.Invariant($"The target formats have the undefined value {(int)format}."));
            }
        }

        if (Profile is not null && !ExportLintProfile.TryParse(Profile, out _))
        {
            ThrowInvalid(
                nameof(Profile),
                "The profile is export: and the name of a format (" + string.Join(", ", ExportLintProfile.Formats) + "), for pdf with a compliance after another colon, as in export:pdf:pdfa-2b.");
        }

        RequireAtLeast(MaxFindingsPerRule, 1, nameof(MaxFindingsPerRule));
        if (!Enum.IsDefined(AiDisclosure))
        {
            ThrowInvalid(nameof(AiDisclosure), "The disclosure policy is not defined.");
        }

        try
        {
            new DisclosureOptions { Text = AiDisclosureText }.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(AiDisclosureText), "AiDisclosureText is invalid: " + exception.Message);
        }

        RequireNotNull(Security, nameof(Security));
        Security.Validate();
        RequireNotNull(Vba, nameof(Vba));
        Vba.Validate();
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireNotNull(Limits, nameof(Limits));
        try
        {
            Limits.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Limits), "Limits is invalid: " + exception.Message);
        }

        RequireNotNull(Resources, nameof(Resources));
        try
        {
            Resources.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Resources), "Resources is invalid: " + exception.Message);
        }

        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
        }
    }
}
