// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Layouts;
using PowerSharp.Export.Web.Semantic;

namespace PowerSharp.Export.Web.Notes;

/// <summary>Writes the speaker notes of a slide as text (T30.06.01, FR-WEB-080, FR-WEB-083). They are never cut, because a page grows with them.</summary>
internal sealed class NotesWriter
{
    private readonly HtmlExportSession _session;
    private readonly SemanticTextWriter _text;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public NotesWriter(HtmlExportSession session)
    {
        _session = session;
        _text = new SemanticTextWriter(session);
    }

    /// <summary>Tells whether a slide has notes to read.</summary>
    public static bool HasNotes(Slide slide)
    {
        return slide.Notes?.NotesText is { } text && text.Paragraphs.Any(SemanticTextWriter.HasContent);
    }

    /// <summary>Writes the notes of a slide that has some.</summary>
    public void Write(HtmlWriter writer, SlideEntry slide)
    {
        NotesSlide notes = slide.Slide.Notes!;
        _ = writer.StartElement("aside").Attribute("class", "ps-notes").Attribute("aria-label", "Speaker notes");
        if (ElementRef.TryOf(notes, out ElementRef? reference))
        {
            _ = writer.Attribute("data-ref", reference.ToString());
        }

        _ = writer.NewLine();
        WriteCaption(writer, _session, "Speaker notes");
        _text.WriteParagraphs(writer, notes.NotesText!.Paragraphs, slide.PageIndex);
        _ = writer.EndElement().NewLine();
    }

    /// <summary>Writes the words above a panel, whose label says the same to a screen reader.</summary>
    public static void WriteCaption(HtmlWriter writer, HtmlExportSession session, string text)
    {
        _ = writer.StartElement("p").Attribute("class", "ps-panel-title").Attribute("aria-hidden", "true");
        PageShell.WriteInterfaceLanguage(writer, session);
        _ = writer.Text(text).EndElement().NewLine();
    }
}
