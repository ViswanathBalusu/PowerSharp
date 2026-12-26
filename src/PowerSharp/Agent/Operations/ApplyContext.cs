// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// What an operation applier works with: the presentation to change, the position of the operation in the batch, and the lists in which
/// it reports the refs it created, changed and deleted (spec 38 sections 6.2 and 6.3, FR-AIX-030, FR-AIX-035).
/// </summary>
/// <remarks>
/// <para>
/// The engine creates one context per operation and applies the operation inside a transaction, which records every model change and
/// rolls it back when the batch fails (FR-AIX-031, FR-AIX-140); an applier only changes the model and reports. The reported refs become the
/// per-operation result of <c>ApplyResult</c>.
/// </para>
/// <para>
/// Each list keeps the order of the first report and ignores a ref that it already holds. Refs are canonical (<see cref="ElementRef.Of(object)"/>
/// gives the ref of a node), so that a result never contains a positional alias or document text.
/// </para>
/// <para>
/// <b>Diagnostics and warnings</b> (FR-DIA-310). Every diagnostic that the model raises while the applier runs lands in
/// <see cref="OperationResult.Diagnostics"/> by itself; code that takes a reporter gets <c>Scope.Diagnostics</c>. A warning of the operation
/// that is only known while it is applied, such as content that could not be kept, is reported with <see cref="ReportWarning"/>.
/// </para>
/// <para>
/// <b>Long operations</b> (FR-AIX-143), such as an import, honour cancellation and report progress. Pass
/// <c>Scope.Cancellation</c> and <see cref="Progress"/> to the library call that does the work, or call <c>Tick</c> on a checkpoint of
/// <see cref="OperationScope.CreateCheckpoint"/> in a loop and report through the phases of <c>Scope.Progress</c>; use one of the two ways
/// to report. The fractions 0 to 1 that the operation reports are mapped to its share of the batch. Let the
/// <see cref="OperationCanceledException"/> out of the applier: the engine rolls the batch back and reports <c>PSA0502</c>. The engine ends the
/// scope after the applier returned; a resource registered with it is released then.
/// </para>
/// </remarks>
public sealed class ApplyContext
{
    private readonly RefList _created = new();
    private readonly RefList _changed = new();
    private readonly RefList _deleted = new();

    // Made on first use for a context outside the engine, which has none of its own.
    private OperationDiagnostics? _diagnostics;

    /// <summary>Creates the context of one operation.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ApplyContext(Presentation presentation, int operationIndex)
        : this(presentation, operationIndex, null, null)
    {
    }

    /// <summary>Creates the context of one operation of a batch.</summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <param name="aliases">The aliases of the batch, or <see langword="null"/> for an empty set.</param>
    /// <param name="resolver">The resolver of refs, or <see langword="null"/> for <see cref="RefResolver.Default"/>.</param>
    /// <param name="diagnostics">The diagnostics and scope of the operation, shared with its validation context, or <see langword="null"/> for its own.</param>
    /// <param name="progress">What receives the progress of a long operation, or <see langword="null"/> when nobody listens.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ApplyContext(
        Presentation presentation,
        int operationIndex,
        BatchAliases? aliases,
        RefResolver? resolver,
        OperationDiagnostics? diagnostics = null,
        IProgress<ProgressInfo>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
        Aliases = aliases ?? new BatchAliases();
        Resolver = resolver ?? RefResolver.Default;
        _diagnostics = diagnostics;
        Progress = progress;
    }

    /// <summary>Gets the presentation to change.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch.</summary>
    public int OperationIndex { get; }

    // An operation whose effect is outside the presentation, such as a call of a service of the host, leaves it out of a dry run.
    internal bool IsDryRun { get; init; }

    // Reads what an operation takes from outside, such as the linked images.
    internal PowerSharp.Primitives.Resources.IResourceResolver? Resources { get; init; }

    // Finds the passwords and certificates that an operation names.
    internal HostSecurityServices Host { get; init; } = HostSecurityServices.None;

    /// <summary>Gets the aliases that earlier operations of the batch declared and bound (FR-AIX-137), the same set the validator saw.</summary>
    public BatchAliases Aliases { get; }

    /// <summary>Gets the resolver that turns refs into model nodes, the same one the validator used.</summary>
    public RefResolver Resolver { get; }

    /// <summary>
    /// Gets the scope the operation runs in, which the engine ends: its <see cref="OperationScope.Cancellation"/>,
    /// <see cref="OperationScope.CreateCheckpoint"/>, <see cref="OperationScope.Progress"/> and <see cref="OperationScope.Diagnostics"/>.
    /// </summary>
    public OperationScope Scope => (_diagnostics ??= new OperationDiagnostics(Progress)).Scope;

    /// <summary>
    /// Gets the handler to pass as the progress option of a library call that does the work of the operation, or <see langword="null"/> when
    /// nobody listens, which such an option accepts.
    /// </summary>
    public IProgress<ProgressInfo>? Progress { get; }

    /// <summary>Gets the diagnostics and warnings of the operation so far, its validation included, in the order they were raised; a copy.</summary>
    public IReadOnlyList<OperationDiagnostic> Diagnostics => (_diagnostics ??= new OperationDiagnostics(Progress)).ToList();

    /// <summary>Gets the refs of the elements the operation created, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Created => _created.View;

    /// <summary>Gets the refs of the elements the operation changed, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Changed => _changed.View;

    /// <summary>Gets the refs of the elements the operation deleted, in the order of their first report.</summary>
    public IReadOnlyList<ElementRef> Deleted => _deleted.View;

    // The layout services of the request, for operations that measure text.
    internal PowerSharp.Formats.LayoutServices Layout { get; init; } = PowerSharp.Formats.LayoutServices.None;

    // The decks that importSlides reads, open until the batch ends.
    internal Slides.ImportSources Sources { get; init; } = new(null);

    // What an operation that holds operations needs of its batch; null outside of an engine.
    internal BatchInfo? Batch { get; init; }

    // Takes the before views of the diff; null when the caller wants none.
    internal DiffRecorder? Recorder { get; init; }

    /// <summary>
    /// Resolves a ref that the operation's validator has checked to the model node it addresses: a canonical ref, an input alias or a
    /// ref that starts with a batch alias (<c>$box/text</c>), against the presentation as the preceding operations left it. An element
    /// below a page that is resolved here is remembered as it is, for the before view of the diff (<see cref="ApplyOptions.ReturnDiff"/>);
    /// call it before changing the element.
    /// </summary>
    /// <typeparam name="TNode">The model type the operation needs, such as <c>Shape</c> or <c>Slide</c>.</typeparam>
    /// <param name="target">The ref text, as the operation has it.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The ref does not resolve to a <typeparamref name="TNode"/>. The validator should have reported that; the engine turns the
    /// exception into <c>PSA3809</c> and rolls the change back.
    /// </exception>
    public TNode ResolveTarget<TNode>(string target)
        where TNode : class
    {
        TNode node = ResolveReference<TNode>(target);

        // A page or the deck is large and rarely what changes; an operation that changes one says so with ReportChanging.
        if (node is not (SlideBase or PowerSharp.Presentation))
        {
            Recorder?.Observe(node);
        }

        return node;
    }

    // Resolves a ref that the operation only reads, such as a parent or the end of a connector.
    internal TNode ResolveReference<TNode>(string target)
        where TNode : class
    {
        ArgumentNullException.ThrowIfNull(target);
        string pointer = "/ops/" + OperationIndex.ToString(CultureInfo.InvariantCulture);
        if (Aliases.Expand(target, OperationIndex, pointer, out string expanded) is null
            && RefAliases.TryNormalize(Presentation, expanded, out ElementRef? reference)
            && Resolver.TryResolve(Presentation, reference, out object? node, out _)
            && node is TNode typed)
        {
            return typed;
        }

        throw new InvalidOperationException(
            "Operation " + OperationIndex.ToString(CultureInfo.InvariantCulture) + " targets '" + MessageText.Sanitize(target) + "', which does not resolve to a "
                + typeof(TNode).Name + "; its validator should have rejected it.");
    }

    /// <summary>Reports an element the operation created.</summary>
    /// <param name="reference">The canonical ref of the new element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportCreated(ElementRef reference)
    {
        _created.Add(reference);
        Recorder?.NoteCreated(reference);
    }

    /// <summary>
    /// Says that the operation is about to change or delete an element that it did not resolve with <see cref="ResolveTarget{TNode}(string)"/>,
    /// or a slide or the deck, so that the diff can show it as it was (<see cref="ApplyOptions.ReturnDiff"/>). Call it before the first
    /// change; it does not by itself put the element into a result list.
    /// </summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportChanging(ElementRef reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        Recorder?.Observe(reference);
    }

    /// <summary>Reports an element the operation changed.</summary>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportChanged(ElementRef reference)
    {
        _changed.Add(reference);
    }

    /// <summary>Reports an element the operation deleted.</summary>
    /// <param name="reference">The canonical ref the element had before it was deleted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public void ReportDeleted(ElementRef reference)
    {
        _deleted.Add(reference);
    }

    /// <summary>Gets what the operation says beyond the refs, or <see langword="null"/>.</summary>
    public System.Text.Json.JsonElement? Data { get; private set; }

    /// <summary>Sets <see cref="Data"/>, which the result of the operation holds.</summary>
    /// <param name="data">A JSON value.</param>
    public void ReportData(System.Text.Json.JsonElement data)
    {
        Data = data;
    }

    /// <summary>
    /// Reports a warning: something the caller should know that does not stop the operation. It lands in
    /// <see cref="OperationResult.Diagnostics"/>; a repeat of a warning already reported, also by the validator, is dropped. An applier cannot
    /// report an error: what can fail is checked by the validator.
    /// </summary>
    /// <param name="code">A registered <c>PSA</c> code, such as <c>PSA0907</c>.</param>
    /// <param name="relativePointer">The pointer of the member it is about relative to the operation, such as <c>/target</c>; empty for the operation as a whole.</param>
    /// <param name="message">The message, written for a model to act on; quote document text only sanitized and truncated.</param>
    /// <param name="target">The canonical text of the ref the warning is about, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">What to do about it, or <see langword="null"/> for the default hint of the code.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/>, <paramref name="relativePointer"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="code"/> is not a registered <c>PSA</c> code, <paramref name="relativePointer"/> is neither empty nor starts with <c>/</c>, or
    /// <paramref name="message"/> is empty.
    /// </exception>
    public void ReportWarning(
        string code,
        string relativePointer,
        string message,
        string? target = null,
        IReadOnlyList<string>? expected = null,
        string? found = null,
        string? hint = null)
    {
        (_diagnostics ??= new OperationDiagnostics(Progress)).Warn(OperationIndex, code, relativePointer, message, target, expected, found, hint);
    }

    // An insertion-ordered set of refs with a read-only view.
    private sealed class RefList
    {
        private readonly List<ElementRef> _items = [];
        private readonly HashSet<ElementRef> _seen = [];

        public RefList()
        {
            View = new ReadOnlyCollection<ElementRef>(_items);
        }

        public ReadOnlyCollection<ElementRef> View { get; }

        public void Add(ElementRef reference)
        {
            ArgumentNullException.ThrowIfNull(reference);
            if (_seen.Add(reference))
            {
                _items.Add(reference);
            }
        }
    }
}
