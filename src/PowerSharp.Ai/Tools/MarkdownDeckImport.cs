// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Tools;

namespace PowerSharp.Ai;

/// <summary>Makes a deck from Markdown for the tool <c>import_markdown</c> (<see cref="ToolsetOptions.MarkdownImporter"/>).</summary>
/// <param name="markdown">The document.</param>
/// <param name="template">The handle of the open deck whose masters and layouts the new deck uses, or <see langword="null"/>.</param>
/// <param name="splitOn">Where slides start, or <see langword="null"/>.</param>
/// <param name="findDeck">Returns the deck of a handle, or <see langword="null"/>.</param>
/// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle.</param>
/// <param name="cancellationToken">Cancels the import.</param>
/// <returns>The new deck, or the error.</returns>
public delegate Task<NewDeckResult> MarkdownDeckImport(
    string markdown,
    string? template,
    string? splitOn,
    Func<string, Presentation?> findDeck,
    Func<Presentation, string> keepDeck,
    CancellationToken cancellationToken);
