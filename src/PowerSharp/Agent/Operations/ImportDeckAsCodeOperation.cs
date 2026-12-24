// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.DeckAsCode;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The operation <c>importDeckAsCode</c> (spec 40 section 12, FR-ENH-903, FR-ENH-904): makes a new deck from the document that <c>exportDeckAsCode</c> gives and returns its handle. It changes no
/// open deck, so it does not run in the engine of the operations; a host keeps the new deck.
/// </summary>
public static class ImportDeckAsCodeOperation
{
    /// <summary>Makes a deck.</summary>
    /// <param name="document">The JSON document (<c>document</c>).</param>
    /// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle. It is called at most once, and neither after an error nor for a dry run.</param>
    /// <param name="findMedia">Returns the content of a media file that the document only names, or <see langword="null"/>. Names are SHA-256 values with an extension, never paths.</param>
    /// <param name="dryRun">Whether the document is only checked: the deck is made and thrown away, and the result has neither a handle nor slides.</param>
    /// <param name="limits">How much is read, or <see langword="null"/> for <see cref="DeckAsCodeLimits.Default"/>.</param>
    /// <returns>The handle and the slides, or <c>PSA4012</c> with the JSON Pointer of the place in the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    public static NewDeckResult Run(string document, Func<Presentation, string> keepDeck, Func<string, ReadOnlyMemory<byte>?>? findMedia = null, bool dryRun = false, DeckAsCodeLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(keepDeck);
        try
        {
            Presentation deck = DeckAsCodeImporter.FromSingleFile(document, findMedia, limits);
            if (!dryRun)
            {
                return NewDeckResult.Keep(deck, null, keepDeck);
            }

            deck.Dispose();
            return NewDeckResult.Checked();
        }
        catch (DeckAsCodeException exception)
        {
            return NewDeckResult.Failed("PSA4012", "/document" + exception.JsonPointer, exception.Message);
        }
        catch (PowerSharpException exception)
        {
            // It passed the schema, but its markup is no presentation.
            return NewDeckResult.Failed("PSA4012", "/document", PsaCodes.Format("PSA4012", exception.Message));
        }
    }
}
