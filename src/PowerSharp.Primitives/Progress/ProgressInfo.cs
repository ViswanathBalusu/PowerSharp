// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// One progress report of a long-running operation, delivered to an <see cref="System.IProgress{T}"/> that the caller put into
/// the operation's options (spec 05 section 3.4, FR-DIA-210).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Fraction"/> is in [0, 1] and never decreases within an operation; the first report is 0 and, when the operation
/// succeeds, the last is 1 (FR-DIA-211). Reports are throttled and delivered synchronously on the worker thread, and an
/// exception thrown by the handler ends the operation (FR-DIA-212, FR-DIA-214); the reporter that enforces this is
/// <c>ProgressReporter</c>, and this type is only the value it delivers.
/// </para>
/// <para>
/// The value is a plain record struct: it compares by value, and it serializes to JSON as an object whose members are the
/// parameter names in camel case (<c>phase</c>, <c>fraction</c>, <c>completed</c>, <c>total</c>, <c>unit</c>, <c>currentItem</c>,
/// <c>slideIndex</c>) when a host configures the usual naming policy, so agent hosts can forward it unchanged.
/// </para>
/// </remarks>
/// <param name="Phase">The kind of work in progress.</param>
/// <param name="Fraction">The completed share of the whole operation, in [0, 1].</param>
/// <param name="Completed">How many <paramref name="Unit"/> of the current phase are done.</param>
/// <param name="Total">How many <paramref name="Unit"/> the current phase has in all, or <see langword="null"/> when that is not known yet.</param>
/// <param name="Unit">What <paramref name="Completed"/> and <paramref name="Total"/> count.</param>
/// <param name="CurrentItem">
/// The item in progress: a part name, a file name or a slide number, or <see langword="null"/>. It <b>never carries document text</b>
/// (FR-DIA-215): no text of a slide, no shape name, no title, no property value, because progress reports go to telemetry, logs
/// and agent transcripts that must not leak the content of a document.
/// </param>
/// <param name="SlideIndex">The zero-based index of the slide in progress, or <see langword="null"/> when the work is not tied to a slide.</param>
public readonly record struct ProgressInfo(
    ProgressPhase Phase,
    double Fraction,
    long Completed,
    long? Total,
    ProgressUnit Unit,
    string? CurrentItem = null,
    int? SlideIndex = null);
