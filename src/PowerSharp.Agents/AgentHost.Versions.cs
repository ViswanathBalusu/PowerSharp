// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agents;

/// <content>
/// What a front end shows about the content and the past of a deck: slides as views, findings, the list of changes, snapshots, and how a slide looked before (FR-AGT-030,
/// FR-AGT-169, FR-AGT-170, FR-AGT-171).
/// </content>
public sealed partial class AgentHost
{
    private SlideViewService Views => new(Options, _workspaces, _workspaces.Snapshots);

    /// <summary>Describes one slide as the tools of the agent do: a <c>DeckView</c> with this slide only (spec 38 section 5).</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="slide">The slide, which may be hidden.</param>
    /// <param name="detail">How much the view has.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The view as JSON. It has text of the deck.</returns>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or the deck has no such slide (<c>PSA3803</c>).</exception>
    public ValueTask<string> GetSlideViewAsync(
        Principal principal, string workspaceId, ElementRef slide, DetailLevel detail = DetailLevel.Content, CancellationToken cancellationToken = default)
    {
        return Views.GetViewAsync(principal, workspaceId, slide, detail, cancellationToken);
    }

    /// <summary>Lists the findings of the deck of a workspace, with the operations that would fix them.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="query">Which findings.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A part of the list.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>), the deck has no such slide (<c>PSA3803</c>), or a number of the query is out of range (<c>PSA4110</c>).
    /// </exception>
    public ValueTask<LintPage> GetLintAsync(Principal principal, string workspaceId, LintQuery query, CancellationToken cancellationToken = default)
    {
        return Views.GetLintAsync(principal, workspaceId, query, cancellationToken);
    }

    /// <summary>Lists what was changed in a workspace, the newest first.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="offset">How many changes are left out from the start of the list.</param>
    /// <param name="limit">The most changes, from 1 to 200.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A part of the list. Undo and redo are no changes of their own: they show in <see cref="ChangeEntry.Status"/>.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>), a number is out of range (<c>PSA4110</c>), or the log cannot be read (<c>PSA4114</c>).
    /// </exception>
    public async ValueTask<ChangePage> GetChangesAsync(
        Principal principal, string workspaceId, int offset = 0, int limit = 50, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken).ConfigureAwait(false);
        return await new ChangeList(Options.WorkspaceStore).ReadAsync(access, offset, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Draws a slide as it was and as it is.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="baseline">The earlier state.</param>
    /// <param name="options">The box that each image has to fit into, and the format.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The images. The deck is as it was before the call.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>); neither state has the slide (<c>PSA3803</c>); or undo does not reach the version, there is no such snapshot, or the box
    /// is empty (<c>PSA4110</c>).
    /// </exception>
    public ValueTask<SlideComparison> CompareSlideAsync(
        Principal principal, string workspaceId, ElementRef slide, SlideBaseline baseline, SlideImageOptions options, CancellationToken cancellationToken = default)
    {
        return Views.CompareAsync(principal, workspaceId, slide, baseline, options, cancellationToken);
    }

    /// <summary>Lists the snapshots of a workspace: the deck as it was saved at the start of each run and at each named checkpoint.</summary>
    /// <param name="principal">Who asks.</param>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The snapshots, the oldest first. There are at most <see cref="AgentHostLimits.MaxSnapshotsPerWorkspace"/>.</returns>
    /// <exception cref="AgentHostException">The principal has no such workspace (<c>PSA4101</c>), or the store failed (<c>PSA4114</c>).</exception>
    public async ValueTask<IReadOnlyList<WorkspaceSnapshot>> GetSnapshotsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken = default)
    {
        using WorkspaceAccess access = await _workspaces.AcquireAsync(principal, workspaceId, exclusive: false, cancellationToken, WorkspacePart.Record).ConfigureAwait(false);
        return await _workspaces.Snapshots.ListAsync(principal, workspaceId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts the deck of a snapshot in the place of the present one. That is one change of a person, which <see cref="UndoAsync"/> takes back while the workspace is loaded. The
    /// restored slides have new IDs. The front end asks for a confirmation first.
    /// </summary>
    /// <param name="edit">The deck, and the version that the person saw.</param>
    /// <param name="number">The <see cref="WorkspaceSnapshot.Number"/>.</param>
    /// <param name="cancellationToken">Cancels the call, which leaves the deck as it was.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="AgentHostException">
    /// The principal has no such workspace (<c>PSA4101</c>), the version is missing or there is no such snapshot (<c>PSA4110</c>), or the snapshot cannot be loaded (<c>PSA4114</c>).
    /// </exception>
    public async ValueTask<UserEditResult> RestoreSnapshotAsync(UserHistoryEdit edit, int number, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        RequireVersion(edit.IfMatchVersion);
        OriginScope origin = OriginOf(edit.Channel);
        using WorkspaceAccess access = await _workspaces.AcquireAsync(edit.Principal, edit.WorkspaceId, exclusive: true, cancellationToken).ConfigureAwait(false);
        long version = await access.ReadAsync(static deck => deck.Version, cancellationToken).ConfigureAwait(false);
        if (version != edit.IfMatchVersion)
        {
            return new UserEditResult(version, version) { ErrorCode = PsaCodes.StaleRead };
        }

        ApplyResult result = await _workspaces.Snapshots.RestoreAsync(access, number, version, origin, cancellationToken).ConfigureAwait(false);
        return new UserEditResult(result.VersionBefore, result.VersionAfter)
        {
            Apply = result,
            ErrorCode = result.Status == ApplyStatus.Rejected && result.Errors.Count > 0 ? result.Errors[0].Code : null,
        };
    }
}
