// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Masters;

/// <summary>What the outline styles of a master page say that is not part of the master's own text styles (FR-ODP-055).</summary>
/// <param name="Name">The <c>style:name</c> of the master page, the prefix of its outline styles.</param>
/// <param name="Subtitle">The text of subtitles, for the subtitle placeholders of the title layouts.</param>
/// <param name="Notes">The text of notes, for the notes master.</param>
internal sealed record OdfOutlineStyles(string Name, ListStyle Subtitle, ListStyle Notes);

/// <summary>
/// Maps the outline styles of a master page (<c>&lt;master&gt;-title</c>, <c>-subtitle</c>, <c>-outline1</c> to <c>-outline9</c>, <c>-notes</c>) to list
/// styles of the model (FR-ODP-055), and the default graphic style to the text of shapes that are no placeholders. A list style of the model has no parent
/// of its own on the master, so every level declares all that its style chain resolves to.
/// </summary>
internal sealed class OutlineStyleMapper
{
    private const string PresentationFamily = "presentation";
    private const string GraphicFamily = "graphic";

    private readonly OdfReadContext _document;
    private readonly OdfListMapper _lists;

    /// <summary>Initializes the mapper.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OutlineStyleMapper(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _lists = new OdfListMapper(document.Resolver, document.Index, document.Scope, document.Losses);
    }

    /// <summary>Gets the style names whose formatting a placeholder of a class inherits: the outline style of its master page.</summary>
    /// <param name="masterPageName">The <c>style:name</c> of the master page.</param>
    /// <param name="presentationClass">The class.</param>
    /// <returns>The style names.</returns>
    public static OdfShapeStyleRefs StylesOf(string masterPageName, string presentationClass)
    {
        ArgumentNullException.ThrowIfNull(masterPageName);
        string suffix = presentationClass switch
        {
            "title" => "-title",
            "subtitle" => "-subtitle",
            "outline" or "text" => "-outline1",
            "notes" => "-notes",
            _ => "-backgroundobjects",
        };
        return new OdfShapeStyleRefs(masterPageName + suffix, null, null, OdfStyleSource.Styles);
    }

    /// <summary>Maps the outline styles of a master page.</summary>
    /// <param name="masterPageName">The <c>style:name</c> of the master page.</param>
    /// <param name="target">The text styles of the master: its title and its body levels 1 to 9.</param>
    /// <returns>The styles that belong elsewhere.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfOutlineStyles Map(string masterPageName, MasterTextStyles target)
    {
        ArgumentNullException.ThrowIfNull(masterPageName);
        ArgumentNullException.ThrowIfNull(target);
        MapStyle(masterPageName + "-title", 0, target.Title);
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            MapStyle(masterPageName + "-outline" + (char)('1' + level), level, target.Body, outline: true);
        }

        MapDefault(target.Other);
        var subtitle = new ListStyle();
        MapStyle(masterPageName + "-subtitle", 0, subtitle);
        var notes = new ListStyle();
        MapStyle(masterPageName + "-notes", 0, notes);
        return new OdfOutlineStyles(masterPageName, subtitle, notes);
    }

    /// <summary>
    /// Maps the default graphic style to the levels of a list style, because the values of a shape that equal it are not declared (FR-ODP-056) and must
    /// still reach the text. A document without a default graphic style leaves the list style as it is.
    /// </summary>
    /// <param name="target">The list style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void MapDefault(ListStyle target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!_document.Index.TryFindDefault(GraphicFamily, out _))
        {
            return;
        }

        OdfStyleLayers layers = _document.ShapeStyles.ModelDefaultLayers();
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            target.ClearLevel(level);
            Apply(target.GetOrCreateLevel(level), layers, OdfStyleSource.Styles, null);
        }
    }

    private void MapStyle(string name, int level, ListStyle target, bool outline = false)
    {
        if (!_document.Index.TryFindCommon(PresentationFamily, name, out OdfStyle style))
        {
            return;
        }

        ParagraphProperties properties = target.GetOrCreateLevel(level);
        IReadOnlyList<OdfStyle> chain = _document.Resolver.GetChain(style).Styles;

        // LibreOffice puts the list style of all levels into the first outline style; the others inherit it. The list styles in its title, subtitle and
        // notes styles say how a list in that text looks: text outside a list, which titles are, has no bullet, so they are not a level of the master.
        bool listed = false;
        for (int i = 0; outline && i < chain.Count && !listed; i++)
        {
            listed = _lists.ApplyOutlineStyle(chain[i], level, properties);
        }

        Length? listMargin = properties.MarginLeft;
        Length? listIndent = properties.Indent;
        Apply(properties, OdfStyleLayers.Create(_document.Resolver, _document.Index).WithChain(style).WithDefault(GraphicFamily), style.Source, style);

        // The indents of a list level add to the margin of the paragraph, so a margin of zero leaves the text where the list puts it.
        if (listed && !HasOwn(style, "margin-left"))
        {
            properties.MarginLeft = listMargin;
        }

        if (listed && !HasOwn(style, "text-indent"))
        {
            properties.Indent = listIndent;
        }
    }

    // Whether the chain of a style, without the default style, sets a paragraph length other than zero.
    private bool HasOwn(OdfStyle style, string localName)
    {
        return _document.Resolver.TryResolveInChain(style, OdfPropertyGroup.Paragraph, Xml.OdfNamespace.Fo, localName, out OdfResolvedValue value)
            && !(Values.OdfLength.TryParse(value.Value, out Length length) && length == Length.Zero);
    }

    private void Apply(ParagraphProperties target, OdfStyleLayers container, OdfStyleSource source, OdfStyle? style)
    {
        var refs = new OdfParagraphStyleRefs(null, null, null, source, style?.Location);
        OdfStyleLayers layers = _document.TextStyles.ResolveParagraphLayers(refs, container);
        var paragraphs = new OdfParagraphPropertiesMapper(_document.TextStyles, _document.Scope, _document.Losses);
        paragraphs.Apply(target, layers, layers.Emit(OdfParagraphPropertiesMapper.Properties, null), style?.Location);
        var runs = new OdfTextPropertiesMapper(_document.Scope, _document.TextStyles, _document.Resolver, _document.Index.FontFaces, container, losses: _document.Losses);
        runs.FormatRun(target.DefaultRunProperties, in refs, []);
    }
}
