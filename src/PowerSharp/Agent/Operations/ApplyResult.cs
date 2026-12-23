// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The outcome of a batch of operations (spec 38 section 6.3).</summary>
public enum ApplyStatus
{
    /// <summary>Every operation was applied (or, in a dry run, would be); an empty batch is applied too.</summary>
    Applied,

    /// <summary>No operation was applied: the request was not read, the version guard failed, an atomic batch failed and was rolled back, or the batch was cancelled (<c>PSA0502</c>).</summary>
    Rejected,

    /// <summary>A batch with <see cref="ApplyOptions.Atomic"/> false was applied in part: some operations failed and were rolled back alone, the others stay.</summary>
    Partial,
}

/// <summary>What happened to one operation of a batch (spec 38 section 6.3).</summary>
public enum OperationStatus
{
    /// <summary>The operation was applied (or, in a dry run, would be), and its changes stay (or would).</summary>
    Applied,

    /// <summary>The operation failed: <see cref="ApplyResult.Errors"/> holds its errors, and whatever it changed was rolled back.</summary>
    Failed,

    /// <summary>
    /// The operation was applied, or was being applied, but a later operation of the atomic batch failed or the batch was cancelled, so its
    /// changes were rolled back with the batch.
    /// </summary>
    RolledBack,

    /// <summary>The operation did not run: the request or an earlier operation of the atomic batch failed first, or the batch was cancelled.</summary>
    Skipped,
}

/// <summary>
/// The result of one operation of a batch (spec 38 section 6.3, FR-AIX-035): its status, the canonical refs of the elements it
/// created, changed and deleted, in the order its applier reported them, and the diagnostics and warnings it raised (FR-DIA-310).
/// </summary>
/// <remarks>
/// <para>
/// The ref lists are filled only for <see cref="OperationStatus.Applied"/>; an operation whose changes were rolled back reports none,
/// because its elements no longer exist. A dry run reports the refs the real run would.
/// </para>
/// <para>
/// <see cref="Diagnostics"/> is filled for every operation that ran, whatever became of it, so that the diagnostics of a failed operation
/// help to correct it; it is empty for <see cref="OperationStatus.Skipped"/>. A ref in it can name an element that was rolled back.
/// </para>
/// </remarks>
public sealed class OperationResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="index">The index in the batch.</param>
    /// <param name="operation">The operation.</param>
    /// <param name="status">The status.</param>
    /// <param name="applied">The context the applier reported to, for an applied operation; otherwise <see langword="null"/>.</param>
    /// <param name="diagnostics">The diagnostics of the operation, or <see langword="null"/> when it did not run.</param>
    internal OperationResult(int index, DeckOperation operation, OperationStatus status, ApplyContext? applied, OperationDiagnostics? diagnostics)
    {
        Index = index;
        Op = operation.Op;
        Id = operation.Id;
        Status = status;
        Created = applied?.Created ?? [];
        Changed = applied?.Changed ?? [];
        Deleted = applied?.Deleted ?? [];
        Data = applied?.Data;
        Diagnostics = diagnostics?.ToList() ?? [];
        HasMoreDiagnostics = diagnostics?.HasMore ?? false;
    }

    // For a result that is read from JSON.
    internal OperationResult(
        int index,
        string op,
        string? id,
        OperationStatus status,
        IReadOnlyList<ElementRef> created,
        IReadOnlyList<ElementRef> changed,
        IReadOnlyList<ElementRef> deleted,
        IReadOnlyList<OperationDiagnostic> diagnostics,
        bool hasMoreDiagnostics,
        System.Text.Json.JsonElement? data = null)
    {
        Data = data;
        Index = index;
        Op = op;
        Id = id;
        Status = status;
        Created = created;
        Changed = changed;
        Deleted = deleted;
        Diagnostics = diagnostics;
        HasMoreDiagnostics = hasMoreDiagnostics;
    }

    /// <summary>Gets the zero-based index of the operation in the batch.</summary>
    public int Index { get; }

    /// <summary>Gets the operation name, such as <c>setText</c>.</summary>
    public string Op { get; }

    /// <summary>Gets the caller's <c>id</c> of the operation, or <see langword="null"/>.</summary>
    public string? Id { get; }

    /// <summary>Gets what happened to the operation.</summary>
    public OperationStatus Status { get; }

    /// <summary>Gets the refs of the elements the operation created.</summary>
    public IReadOnlyList<ElementRef> Created { get; }

    /// <summary>Gets the refs of the elements the operation changed.</summary>
    public IReadOnlyList<ElementRef> Changed { get; }

    /// <summary>Gets the refs the elements the operation deleted had before they were deleted.</summary>
    public IReadOnlyList<ElementRef> Deleted { get; }

    /// <summary>
    /// Gets what the operation says beyond the refs, such as the expansion of <c>animateIntent</c>, or <see langword="null"/>.
    /// </summary>
    public System.Text.Json.JsonElement? Data { get; }

    /// <summary>
    /// Gets what the operation reported without failing for it, in the order it was raised (FR-DIA-310): the diagnostics of the model
    /// (<c>PS</c> codes, such as <c>PS0420</c> for a clamped value) and the warnings of its validator and applier (<c>PSA</c> codes). Errors are in
    /// <see cref="ApplyResult.Errors"/>.
    /// </summary>
    public IReadOnlyList<OperationDiagnostic> Diagnostics { get; }

    /// <summary>Gets a value indicating whether the operation raised more than <see cref="Diagnostics"/> lists (at most 100 diagnostics and 100 warnings).</summary>
    public bool HasMoreDiagnostics { get; }

    /// <summary>Returns the index, the name and the status.</summary>
    /// <returns>The text, such as <c>2 setText Applied</c>.</returns>
    public override string ToString()
    {
        return Index.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Op + " " + Status.ToString();
    }
}

/// <summary>
/// The result of applying a batch of operations to a presentation (spec 38 section 6.3, FR-AIX-035): the status, the deck version
/// before and after, one result per operation, the errors and the lint findings of the changed slides.
/// </summary>
/// <remarks>
/// <para>
/// A dry run (<see cref="IsDryRun"/>) reports what the real run would: the same status, operation results and errors, with
/// <see cref="VersionAfter"/> equal to <see cref="VersionBefore"/>, because the deck and its version are left unchanged (FR-AIX-032). A
/// rejected batch also leaves the version unchanged, so that the caller can correct it and send it again with the same
/// <c>ifMatchVersion</c>.
/// </para>
/// <para>
/// The compact DeckView diff of <see cref="ApplyOptions.ReturnDiff"/> is not part of the result yet; the task that delivers the diff adds it.
/// </para>
/// </remarks>
public sealed partial class ApplyResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="status">The status.</param>
    /// <param name="isDryRun">Whether the batch was a dry run.</param>
    /// <param name="versionBefore">The version before.</param>
    /// <param name="versionAfter">The version after.</param>
    /// <param name="operations">The operation results.</param>
    /// <param name="errors">The errors.</param>
    /// <param name="hasMoreErrors">Whether errors were left out.</param>
    /// <param name="lint">The lint report, or <see langword="null"/>.</param>
    /// <param name="diff">The diff of the batch.</param>
    /// <param name="hasMoreDiff">Whether the diff leaves elements out.</param>
    internal ApplyResult(
        ApplyStatus status,
        bool isDryRun,
        long versionBefore,
        long versionAfter,
        OperationResult[] operations,
        OpError[] errors,
        bool hasMoreErrors,
        LintReport? lint = null,
        DeckViewChange[]? diff = null,
        bool hasMoreDiff = false)
    {
        Diff = Array.AsReadOnly(diff ?? []);
        HasMoreDiff = hasMoreDiff;
        Status = status;
        IsDryRun = isDryRun;
        VersionBefore = versionBefore;
        VersionAfter = versionAfter;
        Operations = Array.AsReadOnly(operations);
        Errors = Array.AsReadOnly(errors);
        HasMoreErrors = hasMoreErrors;
        Lint = lint;
    }

    /// <summary>Gets the outcome of the batch.</summary>
    public ApplyStatus Status { get; }

    /// <summary>Gets a value indicating whether the batch was a dry run, which left the deck unchanged.</summary>
    public bool IsDryRun { get; }

    /// <summary>Gets the deck version (<see cref="Presentation.Version"/>) when the batch began.</summary>
    public long VersionBefore { get; }

    /// <summary>
    /// Gets the deck version after the batch: the version to pass as <c>ifMatchVersion</c> with the next batch. It equals
    /// <see cref="VersionBefore"/> after a dry run, a rejected batch and a batch that changed nothing, unless a change could not be
    /// undone (an internal error, <c>PSA3809</c>), in which case it is the version of the deck as it was left.
    /// </summary>
    public long VersionAfter { get; }

    /// <summary>Gets one result per operation of the batch, in batch order; empty when the request could not be read.</summary>
    public IReadOnlyList<OperationResult> Operations { get; }

    /// <summary>Gets the errors, in batch order and, within an operation, in the order they were found; empty when the batch was applied.</summary>
    public IReadOnlyList<OpError> Errors { get; }

    /// <summary>Gets a value indicating whether there were more errors than <see cref="Errors"/> lists (at most <see cref="OperationEngine.MaxErrors"/>).</summary>
    public bool HasMoreErrors { get; }

    /// <summary>
    /// Gets what structural lint found on the slides that the batch changed (<see cref="ApplyOptions.Lint"/>), with suggested fixes that can be
    /// sent as the next batch; <see langword="null"/> when lint was not asked for or the batch was rejected. A dry run reports the findings
    /// that the real run would. The report has no findings when no slide changed, and findings never make a batch fail.
    /// </summary>
    public LintReport? Lint { get; }

    /// <summary>
    /// Gets the compact before and after views of the elements the batch created, changed and deleted (<see cref="ApplyOptions.ReturnDiff"/>,
    /// FR-AIX-035); empty for a rejected batch and when the diff was not asked for.
    /// </summary>
    public IReadOnlyList<DeckViewChange> Diff { get; }

    /// <summary>Gets a value indicating whether <see cref="Diff"/> leaves elements out because the batch reported more than it holds.</summary>
    public bool HasMoreDiff { get; }

    /// <summary>Gets a value indicating whether every operation was applied (or, in a dry run, would be).</summary>
    public bool Succeeded => Status == ApplyStatus.Applied;
}
