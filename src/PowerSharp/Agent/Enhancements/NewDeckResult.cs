// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.AgentInterface.Tools;

/// <summary>
/// What an operation that makes a deck answers (spec 40 FR-ENH-904), such as <c>mergeDecks</c>, <c>importMarkdown</c> or <c>importDeckAsCode</c>: the handle that the host gave the new
/// deck, its report and its slides, or the error. The decks that the operation read keep their versions.
/// </summary>
public sealed class NewDeckResult
{
    private NewDeckResult(string? deck, IReadOnlyList<ElementRef> created, string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Deck = deck;
        Created = created;
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the handle of the new deck, or <see langword="null"/> when there is none.</summary>
    public string? Deck { get; }

    /// <summary>Gets the refs of the slides of the new deck, in their order; empty when there is none.</summary>
    public IReadOnlyList<ElementRef> Created { get; }

    /// <summary>Gets the report of the operation as compact JSON, or <see langword="null"/> when it has none. It can be there with an error too.</summary>
    public string? Report { get; }

    /// <summary>Gets the code of what is wrong, such as <c>PSA4010</c> for a deck that is not open, or <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the argument that the error is about, such as <c>/markdown</c>, or <see langword="null"/>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong, or <see langword="null"/>.</summary>
    public string? ErrorMessage { get; }

    /// <summary>Hands a new deck over to the host.</summary>
    /// <param name="presentation">The deck. The host owns it when <paramref name="keepDeck"/> returned; when that throws, the deck is disposed.</param>
    /// <param name="report">The report as JSON, or <see langword="null"/>.</param>
    /// <param name="keepDeck">Keeps the deck and returns its handle.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    public static NewDeckResult Keep(Presentation presentation, string? report, Func<Presentation, string> keepDeck)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(keepDeck);
        string? handle = null;
        try
        {
            IReadOnlyList<ElementRef> created = Array.AsReadOnly([.. presentation.Slides.Select(static slide => ElementRef.Of(slide))]);
            handle = keepDeck(presentation);
            return new NewDeckResult(handle, created, report, null, null, null);
        }
        finally
        {
            if (handle is null)
            {
                presentation.Dispose();
            }
        }
    }

    /// <summary>Makes the result of a dry run without an error, which keeps no deck.</summary>
    internal static NewDeckResult Checked()
    {
        return new NewDeckResult(null, [], null, null, null, null);
    }

    /// <summary>Makes the result of an operation that made no deck.</summary>
    /// <param name="code">The registered code, such as <c>PSA4011</c>.</param>
    /// <param name="jsonPointer">The JSON Pointer of the argument that the error is about.</param>
    /// <param name="message">What is wrong.</param>
    /// <param name="report">The report as JSON, or <see langword="null"/>.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty or <see langword="null"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="jsonPointer"/> is <see langword="null"/>.</exception>
    public static NewDeckResult Failed(string code, string jsonPointer, string message, string? report = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(jsonPointer);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new NewDeckResult(null, [], report, code, jsonPointer, message);
    }
}
