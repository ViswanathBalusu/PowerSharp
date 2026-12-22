// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>Makes notes slides from the notes master (spec 07 section 4.4, FR-DOM-061), with the shapes that PowerPoint gives a new notes page.</summary>
internal static class NotesFactory
{
    // The index of the notes body that PowerPoint writes, whatever that of the notes master; the two are matched by type (spec 07 section 6.1).
    private const uint BodyIndex = 1;

    /// <summary>Creates the notes slide of a slide that has none. The caller holds a change batch.</summary>
    internal static NotesSlide Create(Slide slide)
    {
        Presentation presentation = slide.HomePresentation;
        NotesMaster master = presentation.EnsureNotesMaster();
        var notes = new NotesSlide(presentation) { CreationId = presentation.Ids.NewCreationId() };
        AddSlideImage(notes, master);
        AddBody(notes, master);
        slide.Notes = notes;

        HeaderFooterFlags flags = master.HeaderFooter ?? new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: false, DateTime: false);
        ShowItem(notes, master, PlaceholderType.Header, "Header Placeholder ", flags.Header);
        ShowItem(notes, master, PlaceholderType.DateTime, "Date Placeholder ", flags.DateTime);
        ShowItem(notes, master, PlaceholderType.Footer, "Footer Placeholder ", flags.Footer);
        ShowItem(notes, master, PlaceholderType.SlideNumber, "Slide Number Placeholder ", flags.SlideNumber);
        SlideFactory.FillFields(notes, FieldContext.For(notes));
        return notes;
    }

    /// <summary>Adds the body placeholder that holds the text of the notes.</summary>
    internal static Shape AddBody(NotesSlide notes, NotesMaster? master)
    {
        Placeholder marker = Marker(master, PlaceholderType.Body) is { } source
            ? source with { Index = BodyIndex, Size = PlaceholderSize.Full, HasCustomPrompt = false }
            : new Placeholder(PlaceholderType.Body, BodyIndex);
        AutoShape shape = Add(notes, marker, "Notes Placeholder ", ShapeLockFlags.Grouping);
        _ = TextBodyOwner.Ensure(shape);
        return shape;
    }

    private static void AddSlideImage(NotesSlide notes, NotesMaster master)
    {
        if (Marker(master, PlaceholderType.SlideImage) is not null)
        {
            _ = Add(notes, new Placeholder(PlaceholderType.SlideImage), "Slide Image Placeholder ", ShapeLockFlags.Grouping | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio);
        }
    }

    private static Placeholder? Marker(NotesMaster? master, PlaceholderType type)
    {
        return master?.Shapes.Descendants().Select(static shape => shape.Placeholder).FirstOrDefault(marker => marker?.Type == type);
    }

    private static AutoShape Add(NotesSlide notes, Placeholder marker, string name, ShapeLockFlags locks)
    {
        var shape = new AutoShape { Placeholder = marker };
        shape.Locks = locks & shape.SupportedLocks;
        notes.Shapes.Shapes.Add(shape);
        shape.Name = name + (shape.Id - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return shape;
    }

    // An item that the notes master does not have cannot be shown.
    private static void ShowItem(NotesSlide notes, NotesMaster master, PlaceholderType type, string name, bool wanted)
    {
        if (wanted && Marker(master, type) is not null)
        {
            notes.HeaderFooter.SetVisible(type, visible: true);
            if (notes.Shapes.Descendants().FirstOrDefault(shape => shape.Placeholder?.Type == type) is { } item)
            {
                item.Name = name + (item.Id - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}
