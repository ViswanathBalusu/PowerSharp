// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// Turns the tags and artifacts of a display list into the marked-content sequences of one content stream (spec 27 FR-PDF-062, FR-PDF-063,
/// FR-PDF-340, SR-PDF-029, SR-PDF-030).
/// </summary>
/// <remarks>
/// <para>
/// A sequence is opened by the first drawing inside a tag and closed by the next tag or artifact, so each contiguous piece of content has one
/// MCID and a tag that only holds other tags has none. Content outside every tag and artifact becomes a Layout artifact, so nothing is left
/// unmarked. A tag inside an artifact is ignored, because an artifact is not part of the structure.
/// </para>
/// <para>
/// Sequences do not start or end inside a text object: the emitter calls the writer between commands. They may cross <c>q</c> and <c>Q</c>, which
/// ISO 32000-1 section 14.6 allows.
/// </para>
/// </remarks>
internal sealed class MarkedContentWriter
{
    private readonly PdfContentWriter _content;
    private readonly PdfStructureBuilder _structure;
    private readonly int _key;
    private readonly int _stream;
    private readonly DiagnosticsReporter? _untagged;
    private readonly List<Scope> _scopes = [];
    private ArtifactKind _artifact;
    private int _artifactDepth;
    private bool _isOpen;
    private bool _reported;
    private AnnotationStructureWriter.Region? _link;

    /// <summary>Creates the writer of a content stream.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="structure">The structure of the document.</param>
    /// <param name="key">The <c>/StructParents</c> key of the stream.</param>
    /// <param name="stream">The object number of the Form XObject that has the content, or 0 for a page.</param>
    /// <param name="untagged">Receives <c>PS2730</c> for content outside every tag, which PDF/UA asks for; <see langword="null"/> for no report.</param>
    public MarkedContentWriter(PdfContentWriter content, PdfStructureBuilder structure, int key, int stream = 0, DiagnosticsReporter? untagged = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(structure);
        _content = content;
        _structure = structure;
        _key = key;
        _stream = stream;
        _untagged = untagged;
    }

    private enum Scope : byte
    {
        Tag,
        IgnoredTag,
        Artifact,
    }

    /// <summary>Gets the key of the stream, for its <c>/StructParents</c>.</summary>
    public int Key => _key;

    /// <summary>Gets a value that tells whether an artifact is open.</summary>
    public bool IsInArtifact => _artifactDepth > 0;

    /// <summary>Gets the links of the page, or <see langword="null"/> for none.</summary>
    public AnnotationStructureWriter? Links { get; init; }

    /// <summary>Gets or sets the ref of the scene element whose commands follow, for messages.</summary>
    public string? ElementRef { get; set; }

    /// <summary>Creates the writer of a Form XObject that is drawn once, at the current place of the structure.</summary>
    /// <param name="content">The content stream of the form.</param>
    /// <param name="stream">The object number of the form.</param>
    /// <returns>The writer.</returns>
    public MarkedContentWriter ForForm(PdfContentWriter content, int stream)
    {
        return new MarkedContentWriter(content, _structure, _structure.AddStream(), stream, _untagged) { ElementRef = ElementRef, Links = Links };
    }

    /// <summary>Opens a tag.</summary>
    /// <param name="tag">The role and the attributes.</param>
    public void BeginTag(StructureTag tag)
    {
        EndContentOutsideArtifact();
        if (IsInArtifact)
        {
            _scopes.Add(Scope.IgnoredTag);
            return;
        }

        _structure.Open(tag, ElementRef);
        _scopes.Add(Scope.Tag);
    }

    /// <summary>Closes the innermost tag.</summary>
    public void EndTag()
    {
        if (Pop() == Scope.IgnoredTag)
        {
            return;
        }

        CloseLink();
        PdfStructureElement element = _structure.Current;
        if (element.Kids.Count == 0 && (!string.IsNullOrEmpty(element.Tag.AlternateText) || !string.IsNullOrEmpty(element.Tag.ActualText)))
        {
            // What the element says needs a place on the page even when it draws nothing.
            BeginContent();
        }

        EndContent();
        _structure.Close();
    }

    /// <summary>Opens an artifact.</summary>
    /// <param name="kind">Its kind.</param>
    public void BeginArtifact(ArtifactKind kind)
    {
        EndContentOutsideArtifact();
        if (_artifactDepth++ == 0)
        {
            _artifact = kind;
        }

        _scopes.Add(Scope.Artifact);
    }

    /// <summary>Closes the innermost artifact.</summary>
    public void EndArtifact()
    {
        _ = Pop();
        if (--_artifactDepth == 0)
        {
            EndContent();
        }
    }

    /// <summary>Opens the sequence for the content that follows, unless it is open.</summary>
    public void BeginContent()
    {
        if (_isOpen)
        {
            return;
        }

        _isOpen = true;
        if (IsInArtifact || !_structure.IsInTag)
        {
            if (!IsInArtifact)
            {
                ReportUntagged();
            }

            WriteArtifact(IsInArtifact ? _artifact : ArtifactKind.Layout);
            return;
        }

        PdfStructureElement element = _structure.Current;
        int id = _structure.AddContent(_key, _stream);
        bool isSpan = element.Role == StructureRole.Span;
        WriteSequence(StructureAttributeWriter.GetTypeName(element.Role), values =>
        {
            values.WriteName("MCID"u8);
            values.WriteInteger(id);
            if (isSpan && element.Tag.ActualText is { } text)
            {
                // The text stands for all sequences of the element, so the first has it and the others are empty.
                values.WriteName("ActualText"u8);
                values.WriteTextString(element.Kids.Count == 1 ? text : string.Empty);
            }

            if (isSpan && !string.IsNullOrEmpty(element.Tag.Language))
            {
                values.WriteName("Lang"u8);
                values.WriteTextString(element.Tag.Language);
            }
        });
    }

    /// <summary>Closes the open sequence, when there is one. The end of the content stream needs it.</summary>
    public void EndContent()
    {
        if (_isOpen)
        {
            _isOpen = false;
            _content.WriteOperator("EMC"u8);
        }

        if (_link is not null)
        {
            _link = null;
            _structure.Close();
        }
    }

    /// <summary>Opens or closes the element of a link before a run, whose sequence has not begun (FR-PDF-237).</summary>
    /// <param name="run">The run.</param>
    /// <param name="toPage">The matrix from the space of the run to the page, y down.</param>
    public void EnterRun(GlyphRun run, in PdfMatrix toPage)
    {
        if (Links is null || IsInArtifact || !_structure.IsInTag)
        {
            return;
        }

        AnnotationStructureWriter.Region? link = Links.Find(run, toPage);
        if (link is not null && link.Link.Source == _link?.Link.Source)
        {
            Links.Continue(link, run);
            return;
        }

        CloseLink();
        if (link is not null)
        {
            EndContent();
            Links.Open(link, run);
            _link = link;
        }
    }

    /// <summary>
    /// Starts a glyph run: its text belongs to the label of a list when that is open, and it gets a Span when its language is not that of its
    /// element (FR-PDF-347).
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>Whether a Span was opened, which <see cref="EndRun"/> closes.</returns>
    public bool BeginRun(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (IsInArtifact || !_structure.IsInTag || run.GlyphCount == 0)
        {
            return false;
        }

        PdfStructureElement element = _structure.Current;
        if (element.Label is { Length: < 32 } label)
        {
            _ = label.Append(run.SourceText);
        }

        if (run.Language is not { } language || string.Equals(language, element.Language ?? _structure.Language, StringComparison.OrdinalIgnoreCase)
            || LanguageResolver.Resolve(null, language, null) is not { } usable)
        {
            return false;
        }

        BeginContent();
        WriteSequence("Span", values =>
        {
            values.WriteName("Lang"u8);
            values.WriteTextString(usable);
        });
        return true;
    }

    /// <summary>Closes the Span of a run.</summary>
    public void EndRun()
    {
        _content.WriteOperator("EMC"u8);
    }

    private void CloseLink()
    {
        if (_link is not null)
        {
            EndContent();
        }
    }

    // One sequence covers an artifact with everything in it.
    private void EndContentOutsideArtifact()
    {
        if (!IsInArtifact)
        {
            EndContent();
        }
    }

    private Scope Pop()
    {
        if (_scopes.Count == 0)
        {
            throw new InvalidOperationException("No tag or artifact is open.");
        }

        Scope scope = _scopes[^1];
        _scopes.RemoveAt(_scopes.Count - 1);
        return scope;
    }

    // ISO 32000-1 Table 330.
    private void WriteArtifact(ArtifactKind kind)
    {
        WriteSequence("Artifact", values =>
        {
            values.WriteName("Type"u8);
            values.WriteName(kind switch
            {
                ArtifactKind.Background => "Background"u8,
                ArtifactKind.Pagination => "Pagination"u8,
                _ => "Layout"u8,
            });
        });
    }

    private void WriteSequence(string tag, Action<PdfValueWriter> writeProperties)
    {
        ArrayBufferWriter<byte> properties = new(64);
        PdfValueWriter values = new(properties);
        values.BeginDictionary();
        writeProperties(values);
        values.EndDictionary();
        Span<byte> name = stackalloc byte[16];
        _content.WriteNameOperand(name[..System.Text.Encoding.ASCII.GetBytes(tag, name)]);
        _content.WriteSerializedOperand(properties.WrittenSpan);
        _content.WriteOperator("BDC"u8);
    }

    private void ReportUntagged()
    {
        DiagnosticDescriptor descriptor = Diagnostics.DiagnosticDescriptors.UntaggedContentWrappedAsArtifact;
        if (_untagged is null || _reported || !_untagged.IsEnabled(descriptor))
        {
            return;
        }

        _reported = true;
        _untagged.Report(descriptor, new DiagnosticLocation(PageIndex: _structure.PageIndex));
    }
}
