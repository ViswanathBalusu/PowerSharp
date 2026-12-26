// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Ai;
using PowerSharp.Conversion;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>The settings of a <see cref="PowerSharpMcpServer"/>.</summary>
public sealed record PowerSharpMcpServerOptions : OptionsBase
{
    private static readonly Lazy<PowerSharpMcpServerOptions> s_default = new(static () => new PowerSharpMcpServerOptions());

    /// <summary>Gets the default settings: no file access, sessions of the server, and clients of older revisions welcome.</summary>
    public static PowerSharpMcpServerOptions Default => s_default.Value;

    /// <summary>
    /// Gets the directories in which decks can be opened and saved, as absolute paths. Links that lead out of them are refused, and nothing that a client
    /// sends can widen them (FR-AIS-115, FR-AIS-130). Without a directory the tools <c>open_presentation</c> and <c>save_presentation</c> refuse every
    /// path. A relative path in a call is below the first directory.
    /// </summary>
    /// <remarks>
    /// Files are not isolated: every principal of the server can read, and with the scope replace, every file below these directories, also those that another
    /// principal saved. Only open decks belong to one principal. A server for several users needs <see cref="RootsOfPrincipal"/>.
    /// </remarks>
    public IReadOnlyList<string> AllowedRoots { get; init; } = [];

    /// <summary>
    /// Gets what gives each principal directories of its own, by <see cref="McpPrincipal.Id"/> or the principal of <see cref="PowerSharpMcpServer.RunAsync"/>,
    /// or <see langword="null"/>, the default, for <see cref="AllowedRoots"/> for everybody. When it is set, <see cref="AllowedRoots"/> is not used. It returns
    /// absolute paths, or none for a principal without file access, and is called for each call that needs a file, concurrently.
    /// </summary>
    /// <remarks>The ID of a principal comes from a token and can have any character: look it up or hash it, and never make a path of it.</remarks>
    public Func<string, IReadOnlyList<string>>? RootsOfPrincipal { get; init; }

    /// <summary>
    /// Gets whether <c>save_presentation</c> may replace a file when nobody can be asked, that is without <see cref="ToolsetOptions.Approval"/> and with a client
    /// that shows no forms. The default is <see langword="false"/>: such a call is refused.
    /// </summary>
    public bool AllowOverwriteWithoutApproval { get; init; }

    /// <summary>Gets the tools, the approval handler and the size budget. The server sets <see cref="ToolsetOptions.Session"/> itself, for each principal.</summary>
    /// <remarks>
    /// Without <see cref="ToolsetOptions.Approval"/> and with a client that shows no forms there is nobody to ask. Then destructive calls go on for a client on this machine, which is the
    /// one to ask its user, and are refused when they come over HTTP under a name or an address that other machines can reach (D-140).
    /// </remarks>
    public ToolsetOptions Tools { get; init; } = ToolsetOptions.Default;

    /// <summary>
    /// Gets the provider of the sessions, so that decks which the host opened elsewhere are served too (FR-AIS-108), or <see langword="null"/> for sessions
    /// that the server makes with <see cref="Session"/> and closes when it is disposed.
    /// </summary>
    public IPresentationSessionProvider? Sessions { get; init; }

    /// <summary>Gets the settings of the sessions that the server makes itself. They are not used when <see cref="Sessions"/> is set.</summary>
    /// <remarks>The default is that of <see cref="PresentationSessionOptions"/> with files of up to 512 MiB (FR-AIS-131) and the operations of <see cref="ImportOperations.Registry"/>. Without
    /// <see cref="PresentationSessionOptions.Resources"/>, the import operations and <c>describe_import_source</c> read files below the allowed directories, and nothing else reads a file.</remarks>
    public PresentationSessionOptions Session { get; init; } = SessionLimits.DefaultSession;

    /// <summary>
    /// Gets how long a deck stays open that nobody uses, 30 minutes by default (FR-AIS-132), or <see cref="Timeout.InfiniteTimeSpan"/>. Changes that were
    /// not saved are lost with it. It holds for the sessions that the server makes itself.
    /// </summary>
    public TimeSpan DeckIdleTimeout { get; init; } = SessionLimits.DefaultIdleTimeout;

    /// <summary>Gets how long a call may take, 60 seconds by default (FR-AIS-131), or <see cref="Timeout.InfiniteTimeSpan"/>. A call that takes longer is taken back and fails.</summary>
    public TimeSpan CallTimeout { get; init; } = SessionLimits.DefaultCallTimeout;

    /// <summary>
    /// Gets the settings of the audit log, or <see langword="null"/>, the default, for none (NFR-NFR-180). It needs <see cref="ToolsetOptions.UnexpectedError"/>
    /// in <see cref="Tools"/>, which hears of a line that could not be written.
    /// </summary>
    public McpAuditOptions? Audit { get; init; }

    /// <summary>Gets the model for tools that need one (FR-AIS-113), or <see langword="null"/>, the default, for none.</summary>
    public McpModelOptions? Model { get; init; }

    /// <summary>Gets the tools that need <see cref="Model"/>. The tools of the features come with T39.04.03.</summary>
    internal IReadOnlyList<FeatureTool> FeatureTools { get; init; } = Server.FeatureTools.All;

    /// <summary>Gets the clock of the timeouts and of the audit log.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>Gets whether clients of protocol revision 2025-11-25 and earlier are served after their <c>initialize</c> handshake (FR-AIS-126).</summary>
    public bool AcceptLegacyClients { get; init; } = true;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(AllowedRoots, nameof(AllowedRoots));
        RequireNotNull(Tools, nameof(Tools));
        RequireNotNull(Session, nameof(Session));
        if (!SandboxProvider.AreValid(AllowedRoots))
        {
            ThrowInvalid(nameof(AllowedRoots), "AllowedRoots takes absolute paths of directories.");
        }

        if (Tools.Session is not null)
        {
            ThrowInvalid(nameof(Tools), "The server chooses the session for each principal: set Sessions instead of Tools.Session.");
        }

        Tools.Validate();
        Session.Validate();
        Audit?.Validate();
        Model?.Validate();
        if (Audit is not null && Tools.UnexpectedError is null)
        {
            ThrowInvalid(nameof(Audit), "An audit log needs Tools.UnexpectedError, or nobody hears of a line that could not be written.");
        }

        RequireNotNull(TimeProvider, nameof(TimeProvider));
        RequireDuration(DeckIdleTimeout, nameof(DeckIdleTimeout));
        RequireDuration(CallTimeout, nameof(CallTimeout));
    }

    internal static void RequireDuration(TimeSpan value, string name)
    {
        // The upper bound is that of a timer.
        if (value != Timeout.InfiniteTimeSpan && (value <= TimeSpan.Zero || value.TotalMilliseconds > uint.MaxValue - 1))
        {
            ThrowInvalid(name, "The value must be a duration above zero, or Timeout.InfiniteTimeSpan.");
        }
    }
}
