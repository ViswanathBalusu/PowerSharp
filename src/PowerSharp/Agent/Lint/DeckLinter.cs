// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// Checks a deck with the rules of a <see cref="LintRuleRegistry"/> and reports findings with suggested fixes (spec 38 section 7,
/// FR-AIX-050, FR-AIX-160, FR-AIX-161).
/// </summary>
/// <remarks>
/// <para>
/// A run calls every enabled rule, the deck rules once and then the slide rules slide by slide (hidden slides included), in the order of
/// their codes. Rules that need layout measurements are skipped, with a note, when no registered module provides them. The report does not
/// depend on the order in which modules were registered.
/// </para>
/// <para>
/// Lint only reads the presentation, so several runs may go on at once while nobody changes it (spec 01 section 8), and the presentation
/// is usable after a run that was cancelled (FR-DIA-199). A rule that throws is noted and does not stop the run.
/// </para>
/// </remarks>
public sealed class DeckLinter
{
    /// <summary>Creates a linter with the core rules, <see cref="LintRuleRegistry.Core"/>.</summary>
    public DeckLinter()
        : this(LintRuleRegistry.Core)
    {
    }

    /// <summary>Creates a linter with the rules of a registry.</summary>
    /// <param name="registry">The registry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    public DeckLinter(LintRuleRegistry registry)
        : this(registry, RefResolver.Default)
    {
    }

    /// <summary>Creates a linter with the rules of a registry and a resolver that knows the ref steps of area modules.</summary>
    /// <param name="registry">The registry.</param>
    /// <param name="resolver">The resolver that checks the refs of <see cref="LintOptions.Scope"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> or <paramref name="resolver"/> is <see langword="null"/>.</exception>
    public DeckLinter(LintRuleRegistry registry, RefResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(resolver);
        Registry = registry;
        Resolver = resolver;
    }

    /// <summary>Gets the rules.</summary>
    public LintRuleRegistry Registry { get; }

    /// <summary>Gets the resolver that checks the refs of <see cref="LintOptions.Scope"/>.</summary>
    public RefResolver Resolver { get; }

    /// <summary>Checks a presentation.</summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="LintOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the run; it is checked before every call of a rule.</param>
    /// <returns>The findings, and notes about what was not checked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are invalid, or override a threshold that the rule does not have or with a value out of its range.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    /// <exception cref="ResourceLimitExceededException">The run took longer than <see cref="ResourceLimits.MaxDuration"/> (PS0512).</exception>
    public LintReport Lint(Presentation presentation, LintOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        LintOptions effective = options ?? LintOptions.Default;
        effective.Validate();
        using var scope = new OperationScope(
            effective.Limits,
            effective.Diagnostics.CreateReporter(),
            timeProvider: effective.TimeProvider,
            cancellation: cancellationToken);
        return scope.Run(operation => new LintRun(Registry, Resolver, presentation, effective, operation).Execute());
    }
}
