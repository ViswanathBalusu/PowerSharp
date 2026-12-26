// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
using PowerSharp.Security;

namespace PowerSharp.Ai;

/// <summary>The settings of a <see cref="PresentationSession"/>. The defaults are for decks and callers that are not trusted.</summary>
public sealed record PresentationSessionOptions : OptionsBase
{
    /// <summary>The default of <see cref="MaxOpenDecks"/>.</summary>
    public const int DefaultMaxOpenDecks = 8;

    private static readonly Lazy<PresentationSessionOptions> s_default = new(static () => new PresentationSessionOptions());

    /// <summary>Gets the defaults.</summary>
    public static PresentationSessionOptions Default => s_default.Value;

    /// <summary>Gets the most decks that are open at once (FR-AIS-131).</summary>
    public int MaxOpenDecks { get; init; } = DefaultMaxOpenDecks;

    /// <summary>Gets the limits for loading, checking and saving; <see cref="ResourceLimits.Untrusted"/> by default (FR-DIA-132). The size of a file is <see cref="ResourceLimits.MaxInputBytes"/>, and a call of a tool may take <see cref="ResourceLimits.MaxDuration"/>.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Untrusted;

    /// <summary>Gets the operations that a batch can hold; <see cref="OperationRegistry.Core"/> by default.</summary>
    public OperationRegistry Operations { get; init; } = OperationRegistry.Core;

    /// <summary>Gets lint rules in addition to the built-in ones.</summary>
    public IReadOnlyList<ILintRuleModule> LintRules { get; init; } = [];

    /// <summary>Gets the layout services that operations and saves use; those of the rendering package by default.</summary>
    public LayoutServices Layout { get; init; } = RenderingLayoutServices.Default;

    /// <summary>Gets what reads the files that operations and outlines name, or <see langword="null"/>, the default, which refuses them all.</summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>
    /// Gets what reads the files that the import operations and <c>describe_import_source</c> name when <see cref="Resources"/> is <see langword="null"/>. It refuses everything else, so
    /// outlines and features go on as without a resolver.
    /// </summary>
    internal IResourceResolver? ImportFiles { get; init; }

    /// <summary>
    /// Gets what finds the passwords that operations name with a <c>secretRef</c> (FR-SEC-302), or <see langword="null"/>, the default, which refuses them. The names come from a model, so give
    /// only what the session may use.
    /// </summary>
    public ISecretProvider? Secrets { get; init; }

    /// <summary>Gets what finds the certificates that <c>signPresentation</c> names, or <see langword="null"/>, the default, which refuses them.</summary>
    public ICertificateProvider? Certificates { get; init; }

    /// <summary>Gets what stamps the time on signatures of the level <c>baselineT</c>, or <see langword="null"/>, the default, for a host without such a service.</summary>
    public ITimestampClient? Timestamps { get; init; }

    /// <summary>Gets the settings of the undo history of each deck.</summary>
    public HistoryOptions History { get; init; } = HistoryOptions.Default;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxOpenDecks, 1, nameof(MaxOpenDecks));
        RequireNotNull(Limits, nameof(Limits));
        Limits.Validate();
        RequireNotNull(Operations, nameof(Operations));
        RequireNotNull(LintRules, nameof(LintRules));
        RequireNotNull(Layout, nameof(Layout));
        RequireNotNull(History, nameof(History));
        History.Validate();
    }
}
