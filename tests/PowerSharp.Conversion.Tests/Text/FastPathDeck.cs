// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security;
using System.Text;
using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>One piece of a paragraph of the text corpus: a run, a line break or a field.</summary>
internal abstract record Piece;

/// <summary>The text of a run.</summary>
internal sealed record RunPiece(string Text) : Piece;

/// <summary>A line break (<c>a:br</c>).</summary>
internal sealed record BreakPiece : Piece;

/// <summary>A slide-number field with its cached text.</summary>
internal sealed record FieldPiece(string Text) : Piece;

/// <summary>A paragraph of the corpus: its pieces in order; no piece is an empty paragraph.</summary>
internal sealed record ParaSpec(IReadOnlyList<Piece> Pieces)
{
    internal static ParaSpec Empty { get; } = new([]);

    internal static ParaSpec Of(params string[] runs)
    {
        return new ParaSpec([.. runs.Select(static r => (Piece)new RunPiece(r))]);
    }

    internal static ParaSpec Of(params Piece[] pieces)
    {
        return new ParaSpec(pieces);
    }
}

/// <summary>
/// A shape of the corpus: a text shape (<see cref="Paragraphs"/>), a shape without a text body, a group (<see cref="Children"/>) or a table of one
/// cell (<see cref="Table"/>, whose cell holds <see cref="Paragraphs"/>). <see cref="SecondBody"/> writes the text body twice, which no model holds.
/// </summary>
internal sealed record ShapeSpec(
    IReadOnlyList<ParaSpec>? Paragraphs,
    PlaceholderType? Placeholder = null,
    IReadOnlyList<ShapeSpec>? Children = null,
    bool Table = false,
    uint? Id = null,
    bool SecondBody = false);

/// <summary>A slide of the corpus: its shapes in z-order, whether it is hidden and the shapes of its notes slide (null for no notes slide).</summary>
internal sealed record SlideSpec(IReadOnlyList<ShapeSpec> Shapes, bool Hidden = false, IReadOnlyList<ShapeSpec>? Notes = null);

/// <summary>A deck of the corpus.</summary>
internal sealed record DeckSpec(IReadOnlyList<SlideSpec> Slides, int? FirstSlideNumber = null, string? Title = null);

/// <summary>
/// Builds the same deck of the text corpus twice, as a PPTX package for the fast path and as a model for the model path, so that the two answers can be
/// compared. The package is written with the independent <see cref="OpcBuilder"/>. Tables are not part of the model: the options of the comparison leave
/// tables out, which is what the model path does with them.
/// </summary>
internal static class FastPathDeck
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string CoreType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string CoreContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string CoreNamespace = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string DcNamespace = "http://purl.org/dc/elements/1.1/";

    // ---- shorthand for the corpus ----

    internal static ShapeSpec Text(params string[] paragraphs)
    {
        return new ShapeSpec([.. paragraphs.Select(static p => p.Length == 0 ? ParaSpec.Empty : ParaSpec.Of(p))]);
    }

    internal static ShapeSpec Text(PlaceholderType placeholder, params string[] paragraphs)
    {
        return Text(paragraphs) with { Placeholder = placeholder };
    }

    // ---- the package ----

    /// <summary>Writes the deck as a PPTX package: slide k has the slide id 256 + k unless <paramref name="slideIds"/> says otherwise (0 for no id).</summary>
    internal static byte[] ToPackage(DeckSpec deck, IReadOnlyList<long>? slideIds = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        if (deck.Title is not null)
        {
            builder.AddPackageRelationship(CoreType, "docProps/core.xml");
            builder.AddPart(new BuilderPart(
                "/docProps/core.xml",
                CoreContentType,
                "<cp:coreProperties xmlns:cp=\"" + CoreNamespace + "\" xmlns:dc=\"" + DcNamespace + "\"><dc:title>" + SecurityElement.Escape(deck.Title) + "</dc:title></cp:coreProperties>"));
        }

        var ids = new StringBuilder();
        for (int k = 0; k < deck.Slides.Count; k++)
        {
            long id = slideIds is null ? 256 + k : slideIds[k];
            ids.Append("<p:sldId ").Append(id == 0 ? string.Empty : "id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" ").Append("r:id=\"rId").Append((k + 1).ToString(CultureInfo.InvariantCulture)).Append("\"/>");
        }

        string first = deck.FirstSlideNumber is { } n ? "firstSlideNum=\"" + n.ToString(CultureInfo.InvariantCulture) + "\"" : string.Empty;
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + first + "><p:sldIdLst>" + ids + "</p:sldIdLst></p:presentation>");
        for (int k = 0; k < deck.Slides.Count; k++)
        {
            SlideSpec spec = deck.Slides[k];
            string number = (k + 1).ToString(CultureInfo.InvariantCulture);
            presentation.AddRelationship(Odr + "slide", "slides/slide" + number + ".xml", id: "rId" + number);
            var slide = new BuilderPart("/ppt/slides/slide" + number + ".xml", Pml + "slide+xml", Part("sld", spec.Shapes, spec.Hidden ? "show=\"0\"" : null));
            if (spec.Notes is not null)
            {
                slide.AddRelationship(Odr + "notesSlide", "../notesSlides/notesSlide" + number + ".xml", id: "rIdNotes");
                builder.AddPart(new BuilderPart("/ppt/notesSlides/notesSlide" + number + ".xml", Pml + "notesSlide+xml", Part("notes", spec.Notes, null)));
            }

            builder.AddPart(slide);
        }

        builder.AddPart(presentation);
        return builder.Build();
    }

    private static string Part(string root, IReadOnlyList<ShapeSpec> shapes, string? attributes)
    {
        var next = new IdSource();
        return "<p:" + root + " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" " + attributes + "><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + string.Concat(shapes.Select(s => ShapeXml(s, next)))
            + "</p:spTree></p:cSld></p:" + root + ">";
    }

    private sealed class IdSource
    {
        private uint _next = 2;

        internal uint Next()
        {
            return _next++;
        }
    }

    private static string ShapeXml(ShapeSpec shape, IdSource ids)
    {
        string id = (shape.Id ?? ids.Next()).ToString(CultureInfo.InvariantCulture);
        if (shape.Children is not null)
        {
            return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id + "\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
                + string.Concat(shape.Children.Select(c => ShapeXml(c, ids))) + "</p:grpSp>";
        }

        if (shape.Table)
        {
            return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"t\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm/>"
                + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"1\"/></a:tblGrid>"
                + "<a:tr h=\"1\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/>" + ParagraphsXml(shape.Paragraphs ?? []) + "</a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        }

        string placeholder = shape.Placeholder switch
        {
            null => string.Empty,
            PlaceholderType.Title => "<p:ph type=\"title\"/>",
            PlaceholderType.Body => "<p:ph type=\"body\" idx=\"1\"/>",
            PlaceholderType.SlideImage => "<p:ph type=\"sldImg\"/>",
            PlaceholderType.Footer => "<p:ph type=\"ftr\" idx=\"11\"/>",
            _ => "<p:ph/>",
        };
        string body = shape.Paragraphs is null ? string.Empty : "<p:txBody><a:bodyPr/><a:lstStyle/>" + ParagraphsXml(shape.Paragraphs) + "</p:txBody>";
        if (shape.SecondBody)
        {
            body += body;
        }

        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"s\"/><p:cNvSpPr/><p:nvPr>" + placeholder + "</p:nvPr></p:nvSpPr><p:spPr/>" + body + "</p:sp>";
    }

    private static string ParagraphsXml(IReadOnlyList<ParaSpec> paragraphs)
    {
        var xml = new StringBuilder();
        foreach (ParaSpec paragraph in paragraphs)
        {
            xml.Append("<a:p>");
            foreach (Piece piece in paragraph.Pieces)
            {
                switch (piece)
                {
                    case RunPiece run:
                        xml.Append("<a:r><a:rPr/><a:t>").Append(SecurityElement.Escape(run.Text)).Append("</a:t></a:r>");
                        break;
                    case BreakPiece:
                        xml.Append("<a:br><a:rPr/></a:br>");
                        break;
                    case FieldPiece field:
                        xml.Append("<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr/><a:t>").Append(SecurityElement.Escape(field.Text)).Append("</a:t></a:fld>");
                        break;
                    default:
                        throw new InvalidOperationException("Unknown piece.");
                }
            }

            xml.Append(paragraph.Pieces.Count == 0 ? "<a:endParaRPr/></a:p>" : "</a:p>");
        }

        return xml.ToString();
    }

    // ---- the model ----

    /// <summary>Builds the deck as a model; the sources hand it the text bodies and the notes slides, as the model path reads them.</summary>
    internal static (Presentation Presentation, TraversalSources Sources) ToModel(DeckSpec deck)
    {
        Presentation presentation = TraversalDeck.NewPresentation();
        if (deck.FirstSlideNumber is { } first)
        {
            presentation.FirstSlideNumber = first;
        }

        if (deck.Title is not null)
        {
            presentation.Properties.Core.Title = deck.Title;
        }

        var bodies = new Dictionary<string, IReadOnlyList<Paragraph>>(StringComparer.Ordinal);
        var notes = new Dictionary<Slide, NotesSlide>();
        int names = 0;
        foreach (SlideSpec spec in deck.Slides)
        {
            Slide slide = TraversalDeck.AddSlide(presentation, spec.Hidden);
            AddShapes(slide.Shapes.Shapes, spec.Shapes, bodies, ref names);
            if (spec.Notes is not null)
            {
                NotesSlide page = TraversalDeck.NewNotesSlide(presentation, "notes" + names.ToString(CultureInfo.InvariantCulture));
                AddShapes(page.Shapes.Shapes, spec.Notes, bodies, ref names);
                notes[slide] = page;
            }
        }

        return (presentation, new TraversalSources(slide => notes.GetValueOrDefault(slide), shape => bodies.GetValueOrDefault(shape.Name)));
    }

    private static void AddShapes(ShapeCollection into, IReadOnlyList<ShapeSpec> shapes, Dictionary<string, IReadOnlyList<Paragraph>> bodies, ref int names)
    {
        foreach (ShapeSpec spec in shapes)
        {
            string name = "shape" + (names++).ToString(CultureInfo.InvariantCulture);
            if (spec.Children is not null)
            {
                GroupShape group = TraversalDeck.AddGroup(into, name);
                AddShapes(group.Shapes, spec.Children, bodies, ref names);
                continue;
            }

            if (spec.Table)
            {
                // The model path leaves tables out (IncludeTables is off in the comparison), so the model holds no shape for it.
                continue;
            }

            AutoShape shape = TraversalDeck.AddShape(into, name);
            if (spec.Placeholder is { } type)
            {
                shape.Placeholder = new Placeholder(type);
            }

            if (spec.Paragraphs is not null)
            {
                bodies[name] = [.. spec.Paragraphs.Select(ToParagraph)];
            }
        }
    }

    private static Paragraph ToParagraph(ParaSpec spec)
    {
        var paragraph = new Paragraph();
        foreach (Piece piece in spec.Pieces)
        {
            switch (piece)
            {
                case RunPiece run:
                    _ = paragraph.AppendRun(run.Text);
                    break;
                case BreakPiece:
                    _ = paragraph.AppendLineBreak();
                    break;
                case FieldPiece field:
                    paragraph.AppendField(FieldType.SlideNumber).CachedText = field.Text;
                    break;
                default:
                    throw new InvalidOperationException("Unknown piece.");
            }
        }

        return paragraph;
    }
}
