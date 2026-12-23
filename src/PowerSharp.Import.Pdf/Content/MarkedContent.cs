// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>A marked-content sequence (ISO 32000-2 section 14.6) with the sequences around it. Immutable, so the marks inside share it.</summary>
internal sealed class MarkedContentScope
{
    /// <summary>Gets the sequence around this one, or <see langword="null"/>.</summary>
    public MarkedContentScope? Parent { get; private init; }

    /// <summary>Gets the tag.</summary>
    public required PdfName Tag { get; init; }

    /// <summary>Gets the property list, or <see langword="null"/>.</summary>
    public PdfDictionary? Properties { get; private init; }

    /// <summary>Gets a value that tells whether the sequence and all around it are visible optional content or none.</summary>
    public bool IsVisible { get; private init; }

    /// <summary>Gets a value that tells whether the sequence or one around it is an artifact: no part of the text of the document.</summary>
    public bool IsArtifact { get; private init; }

    /// <summary>Gets the marked-content identifier of the sequence or of the nearest one around it that has one.</summary>
    public int? Mcid { get; private init; }

    /// <summary>Gets the language, that of the nearest sequence that states one.</summary>
    public string? Language { get; private init; }

    /// <summary>Gets the text that replaces the content of this sequence, <c>/ActualText</c>; that of a sequence around it is there.</summary>
    public string? ActualText { get; private init; }

    /// <summary>Gets the alternate description of this sequence, <c>/Alt</c>.</summary>
    public string? Alternate { get; private init; }

    /// <summary>Gets the expansion of the abbreviation that this sequence is, <c>/E</c>.</summary>
    public string? Expansion { get; private init; }

    /// <summary>Makes a sequence inside another one.</summary>
    /// <param name="parent">The sequence around it, or <see langword="null"/>.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="properties">The property list, a reference to it, or <see langword="null"/>.</param>
    /// <param name="document">The document.</param>
    /// <returns>The sequence.</returns>
    public static MarkedContentScope Create(MarkedContentScope? parent, PdfName tag, PdfObject? properties, PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        PdfDictionary? dictionary = store.Resolve(properties).AsDictionary();
        long? identifier = store.Resolve(dictionary?.Get("MCID"u8)).AsInteger();
        return new MarkedContentScope
        {
            Parent = parent,
            Tag = tag,
            Properties = dictionary,
            IsVisible = parent?.IsVisible != false && (!tag.Equals("OC"u8) || document.OptionalContent.IsVisible(properties)),
            IsArtifact = parent?.IsArtifact == true || tag.Equals("Artifact"u8),
            Mcid = identifier is >= 0 and <= int.MaxValue ? (int)identifier : parent?.Mcid,
            Language = Text("Lang"u8) ?? parent?.Language,
            ActualText = Text("ActualText"u8),
            Alternate = Text("Alt"u8),
            Expansion = Text("E"u8),
        };

        string? Text(ReadOnlySpan<byte> key)
        {
            return store.Resolve(dictionary?.Get(key)).AsString() is { } text ? PdfTextString.Decode(text, store.Guard.Aggregator).Text : null;
        }
    }
}

/// <summary>A marked-content point: <c>MP</c> or <c>DP</c>.</summary>
/// <param name="Tag">The tag.</param>
/// <param name="Properties">The property list, or <see langword="null"/>.</param>
/// <param name="MarkIndex">The number of marks in front of the point.</param>
internal sealed record MarkedPoint(PdfName Tag, PdfDictionary? Properties, int MarkIndex);

/// <summary>The open marked-content sequences (spec 31 FR-IMP-129). Like the graphics states, each content stream has its own part of the stack.</summary>
/// <param name="document">The document.</param>
internal sealed class MarkedContentStack(PdfDocument document)
{
    /// <summary>The most sequences inside of each other that are kept. Deeper ones are counted, and their marks belong to the last one that is kept.</summary>
    public const int MaxDepth = 256;

    private readonly Stack<MarkedContentScope> _open = new();
    private int _floor;
    private int _skipped;

    /// <summary>Gets the innermost sequence, or <see langword="null"/>.</summary>
    public MarkedContentScope? Current => _open.TryPeek(out MarkedContentScope? scope) ? scope : null;

    /// <summary>Gets a value that tells whether content is visible here.</summary>
    public bool IsVisible => Current?.IsVisible != false;

    /// <summary>Begins a sequence, <c>BMC</c> or <c>BDC</c>.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="properties">The property list, a reference to it, or <see langword="null"/>.</param>
    public void Begin(PdfName tag, PdfObject? properties)
    {
        if (_open.Count >= MaxDepth)
        {
            _skipped++;
            Recovered(1);
            return;
        }

        _open.Push(MarkedContentScope.Create(Current, tag, properties, document));
    }

    /// <summary>Ends the innermost sequence, <c>EMC</c>. One without a beginning in its content stream is ignored (PS3104).</summary>
    public void End()
    {
        if (_skipped > 0)
        {
            _skipped--;
        }
        else if (_open.Count > _floor)
        {
            _ = _open.Pop();
        }
        else
        {
            Recovered(1);
        }
    }

    /// <summary>Begins the content stream of a form.</summary>
    /// <returns>A mark for <see cref="Leave"/>.</returns>
    public (int Floor, int Skipped) Enter()
    {
        (int, int) mark = (_floor, _skipped);
        _floor = _open.Count;
        _skipped = 0;
        return mark;
    }

    /// <summary>Ends the content stream of a form, and with it the sequences that are open in it (PS3104).</summary>
    /// <param name="mark">The result of <see cref="Enter"/>.</param>
    public void Leave((int Floor, int Skipped) mark)
    {
        int open = _open.Count - _floor + _skipped;
        if (open > 0)
        {
            Recovered(open);
        }

        while (_open.Count > _floor)
        {
            _ = _open.Pop();
        }

        (_floor, _skipped) = mark;
    }

    private void Recovered(int count)
    {
        document.Store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, null, count);
    }
}
