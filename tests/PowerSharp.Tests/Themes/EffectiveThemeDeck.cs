// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>A presentation with one page of every kind, linked, whose masters have themes with a distinct accent 1.</summary>
internal sealed class EffectiveThemeDeck
{
    public static readonly ColorSpec MasterAccent = ColorSpec.FromSrgb(0xAA, 0x11, 0x22);
    public static readonly ColorSpec NotesAccent = ColorSpec.FromSrgb(0x11, 0xAA, 0x22);
    public static readonly ColorSpec HandoutAccent = ColorSpec.FromSrgb(0x11, 0x22, 0xAA);

    public EffectiveThemeDeck()
    {
        Presentation = Presentation.Create();
        Master = new SlideMaster(Presentation);
        Presentation.PageIds.AssignNewId(Master);
        Presentation.Masters.AttachLast(Master);
        Layout = new SlideLayout(Presentation);
        Presentation.PageIds.AssignNewId(Layout);
        Master.Layouts.AttachLast(Layout);
        Slide = new Slide(Presentation);
        Presentation.PageIds.AssignNewId(Slide);
        Presentation.Slides.AttachLast(Slide);
        Slide.Layout = Layout;
        NotesMaster = new NotesMaster(Presentation);
        _ = Presentation.SetNotesMaster(NotesMaster);
        HandoutMaster = new HandoutMaster(Presentation);
        _ = Presentation.SetHandoutMaster(HandoutMaster);
        Notes = new NotesSlide(Presentation);
        Slide.Notes = Notes;
        Master.Theme.Colors.Accent1 = MasterAccent;
        NotesMaster.Theme.Colors.Accent1 = NotesAccent;
        HandoutMaster.Theme.Colors.Accent1 = HandoutAccent;
        Presentation.EditDiagnostics = new DiagnosticsReporter(Sink);
    }

    public Presentation Presentation { get; }

    public SlideMaster Master { get; }

    public SlideLayout Layout { get; }

    public Slide Slide { get; }

    public NotesMaster NotesMaster { get; }

    public HandoutMaster HandoutMaster { get; }

    public NotesSlide Notes { get; }

    public RecordingDiagnosticsSink Sink { get; } = new();

    public SlideBase[] Pages => [Slide, Layout, Master, Notes, NotesMaster, HandoutMaster];
}
