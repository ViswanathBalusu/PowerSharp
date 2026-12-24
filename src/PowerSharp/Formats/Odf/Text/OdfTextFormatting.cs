// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// The formatting mappers of text (paragraph properties, run properties, lists) for the shape whose text is being read. The mapper of lists serves the
/// whole part, because lists continue one another across shapes; the other two are set up per shape (<see cref="Begin"/>).
/// </summary>
internal sealed class OdfTextFormatter : IOdfTextExtension
{
    private readonly OdfReadContext _document;
    private readonly OdfParagraphPropertiesMapper _paragraphs;
    private readonly OdfListMapper _lists;
    private OdfTextPropertiesMapper _runs;

    /// <summary>Initializes the formatter.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfTextFormatter(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _paragraphs = new OdfParagraphPropertiesMapper(document.TextStyles, document.Scope, document.Losses);
        _lists = new OdfListMapper(document.Resolver, document.Index, document.Scope, document.Losses) { ParagraphMapper = _paragraphs };
        _runs = CreateRuns(null, null);
    }

    /// <summary>Sets the shape whose text comes next.</summary>
    /// <param name="styles">The style names of the shape.</param>
    /// <param name="inherited">The style names whose formatting the model inherits, or <see langword="null"/> for the default text style.</param>
    /// <param name="inheritedLevels">The list style whose levels the text inherits, or <see langword="null"/>.</param>
    public void Begin(OdfShapeStyleRefs styles, OdfShapeStyleRefs? inherited, ListStyle? inheritedLevels)
    {
        OdfStyleLayers container = _document.ShapeStyles.ResolveTextLayers(styles);

        // A producer need not define an outline style for every class; without one the text inherits what a free shape does.
        OdfStyleLayers baseline = inherited is { PresentationStyleName: { } name } refs && _document.Index.TryFindCommon(OdfStyleFamily.Presentation, name, out _)
            ? _document.TextStyles.ResolveParagraphLayers(new OdfParagraphStyleRefs(null, null, null, refs.Source), _document.ShapeStyles.ResolveTextLayers(refs))
            : _document.TextStyles.ModelDefaultLayers();
        SetLayers(container, baseline, inheritedLevels);
    }

    /// <summary>Sets the table cell whose text comes next. The model gives it the default text style.</summary>
    /// <param name="container">The formatting that the style of the cell gives its text, or <see langword="null"/>.</param>
    public void BeginCell(OdfStyleLayers? container)
    {
        SetLayers(container, _document.TextStyles.ModelDefaultLayers(), null);
    }

    /// <inheritdoc/>
    public void BeginTextBody()
    {
        _lists.BeginTextBody();
    }

    /// <inheritdoc/>
    public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
    {
        _paragraphs.FormatParagraph(paragraph, in refs);
    }

    /// <inheritdoc/>
    public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        _runs.FormatRun(target, in paragraph, spans);
    }

    /// <inheritdoc/>
    public void FormatParagraphList(Paragraph paragraph, in OdfParagraphStyleRefs refs, OdfListPosition? list)
    {
        _lists.FormatParagraphList(paragraph, in refs, list);
    }

    private void SetLayers(OdfStyleLayers? container, OdfStyleLayers baseline, ListStyle? inheritedLevels)
    {
        _paragraphs.Container = container;
        _paragraphs.Inherited = baseline;
        _runs = CreateRuns(container, baseline);
        _lists.InheritedLevel = inheritedLevels is null ? null : inheritedLevels.GetLevel;
    }

    private OdfTextPropertiesMapper CreateRuns(OdfStyleLayers? container, OdfStyleLayers? inherited)
    {
        return new OdfTextPropertiesMapper(_document.Scope, _document.TextStyles, _document.Resolver, _document.Index.FontFaces, container, inherited, _document.Losses);
    }
}

/// <summary>The one extension a text reader takes: formatting and lists from an <see cref="OdfTextFormatter"/>, links and fields from an <see cref="OdfFieldMapper"/>.</summary>
internal sealed class OdfTextComposition : IOdfTextExtension
{
    private readonly OdfTextFormatter _formatter;
    private readonly OdfFieldMapper _fields;
    private readonly InlineImageConverter? _images;

    /// <summary>Initializes the composition.</summary>
    /// <param name="formatter">The formatting.</param>
    /// <param name="fields">The links and fields; it formats the runs it makes with the same formatter.</param>
    /// <param name="images">The converter of the images in the text, or <see langword="null"/> to keep them as preserved items.</param>
    /// <exception cref="ArgumentNullException"><paramref name="formatter"/> or <paramref name="fields"/> is <see langword="null"/>.</exception>
    public OdfTextComposition(OdfTextFormatter formatter, OdfFieldMapper fields, InlineImageConverter? images = null)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        ArgumentNullException.ThrowIfNull(fields);
        _formatter = formatter;
        _fields = fields;
        _images = images;
    }

    /// <inheritdoc/>
    public void BeginTextBody()
    {
        _formatter.BeginTextBody();
    }

    /// <inheritdoc/>
    public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
    {
        _formatter.FormatParagraph(paragraph, in refs);
    }

    /// <inheritdoc/>
    public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
        _formatter.FormatRun(target, in paragraph, spans);
    }

    /// <inheritdoc/>
    public void FormatParagraphList(Paragraph paragraph, in OdfParagraphStyleRefs refs, OdfListPosition? list)
    {
        _formatter.FormatParagraphList(paragraph, in refs, list);
    }

    /// <inheritdoc/>
    public bool TryReadInline(XmlReader reader, OdfInlineSink sink)
    {
        return _images?.TryRead(reader, sink) == true || _fields.TryReadInline(reader, sink);
    }
}
