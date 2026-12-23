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
    private static readonly PdfName s_object = new([]);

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

    /// <summary>Gets what the structure knows the content by: the nearest sequence with an identifier or the nearest object, or <see langword="null"/>.</summary>
    public StructureKey? Structure { get; private init; }

    /// <summary>Gets the language, that of the nearest sequence that states a valid one; <see cref="LanguageTag.Unknown"/> when it is said to be not known.</summary>
    public string? Language { get; private init; }

    /// <summary>Gets the language when a sequence inside of the element that <see cref="Structure"/> leads to states it.</summary>
    public string? InnerLanguage { get; private init; }

    /// <summary>Gets the text that replaces the content of this sequence, <c>/ActualText</c>; that of a sequence around it is there.</summary>
    public string? ActualText { get; private init; }

    /// <summary>Gets the alternate description of this sequence, <c>/Alt</c>.</summary>
    public string? Alternate { get; private init; }

    /// <summary>Gets the expansion of the abbreviation that this sequence is, <c>/E</c>.</summary>
    public string? Expansion { get; private init; }

    /// <summary>Makes the scope of an image or form that is content of the structure as a whole.</summary>
    /// <param name="parent">The sequence around it, or <see langword="null"/>.</param>
    /// <param name="key">The key of the object.</param>
    /// <returns>The scope.</returns>
    public static MarkedContentScope ForObject(MarkedContentScope? parent, StructureKey key)
    {
        return new MarkedContentScope
        {
            Parent = parent,
            Tag = s_object,
            IsVisible = parent?.IsVisible != false,
            IsArtifact = parent?.IsArtifact == true,
            Mcid = parent?.Mcid,
            Structure = key,
            Language = parent?.Language,
        };
    }

    /// <summary>Makes a sequence inside another one.</summary>
    /// <param name="parent">The sequence around it, or <see langword="null"/>.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="properties">The property list, a reference to it, or <see langword="null"/>.</param>
    /// <param name="document">The document.</param>
    /// <param name="owner">The <c>/StructParents</c> of the page or form, or <see langword="null"/>.</param>
    /// <returns>The sequence.</returns>
    public static MarkedContentScope Create(MarkedContentScope? parent, PdfName tag, PdfObject? properties, PdfDocument document, long? owner = null)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        PdfDictionary? dictionary = store.Resolve(properties).AsDictionary();
        int? identifier = store.Resolve(dictionary?.Get("MCID"u8)).AsInteger() is >= 0 and <= int.MaxValue and var number ? (int)number : null;
        StructureKey? key = identifier is { } known && owner is { } parents ? new StructureKey(parents, known) : null;
        string? language = LanguageTag.Check(Text("Lang"u8));
        return new MarkedContentScope
        {
            Parent = parent,
            Tag = tag,
            Properties = dictionary,
            IsVisible = parent?.IsVisible != false && (!tag.Equals("OC"u8) || document.OptionalContent.IsVisible(properties)),
            IsArtifact = parent?.IsArtifact == true || tag.Equals("Artifact"u8),
            Mcid = identifier ?? parent?.Mcid,
            Structure = key ?? parent?.Structure,
            Language = language ?? parent?.Language,
            InnerLanguage = language ?? (key is null ? parent?.InnerLanguage : null),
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
    private long? _owner;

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

        _open.Push(MarkedContentScope.Create(Current, tag, properties, document, _owner));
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

    /// <summary>Gets the scope of an image or form.</summary>
    /// <param name="dictionary">The dictionary of the XObject.</param>
    /// <returns>A scope of its own when the structure refers to the object, else the innermost sequence.</returns>
    public MarkedContentScope? GetScope(PdfDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        return document.Store.Resolve(dictionary.Get("StructParent"u8)).AsInteger() is { } key
            ? MarkedContentScope.ForObject(Current, new StructureKey(key, StructureKey.WholeObject)) : Current;
    }

    /// <summary>Begins the content stream of a page or form.</summary>
    /// <param name="dictionary">The dictionary of the page or form, or <see langword="null"/> for other content.</param>
    /// <returns>A mark for <see cref="Leave"/>.</returns>
    public State Enter(PdfDictionary? dictionary = null)
    {
        var mark = new State(_floor, _skipped, _owner, _open.Count);
        if (dictionary is not null)
        {
            _owner = document.Store.Resolve(dictionary.Get("StructParents"u8)).AsInteger();
            if (GetScope(dictionary) is { } scope && !ReferenceEquals(scope, Current))
            {
                _open.Push(scope);
            }
        }

        _floor = _open.Count;
        _skipped = 0;
        return mark;
    }

    /// <summary>Ends the content stream of a form, and with it the sequences that are open in it (PS3104).</summary>
    /// <param name="mark">The result of <see cref="Enter"/>.</param>
    public void Leave(State mark)
    {
        int open = _open.Count - _floor + _skipped;
        if (open > 0)
        {
            Recovered(open);
        }

        while (_open.Count > mark.Count)
        {
            _ = _open.Pop();
        }

        (_floor, _skipped, _owner) = (mark.Floor, mark.Skipped, mark.Owner);
    }

    /// <summary>What the stack was when a content stream began.</summary>
    /// <param name="Floor">The number of sequences that the stream around it cannot end.</param>
    /// <param name="Skipped">The number of sequences that were too deep.</param>
    /// <param name="Owner">The <c>/StructParents</c> of the stream around it.</param>
    /// <param name="Count">The number of open sequences.</param>
    public readonly record struct State(int Floor, int Skipped, long? Owner, int Count);

    private void Recovered(int count)
    {
        document.Store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, null, count);
    }
}
