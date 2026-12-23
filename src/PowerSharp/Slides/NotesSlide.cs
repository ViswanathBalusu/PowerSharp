// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>The notes page of one slide (<c>p:notes</c>, spec 07 section 4.4).</summary>
/// <remarks>
/// The notes-specific members of spec 07 section 3.4 are added by later tasks: the slide link and lifecycle
/// (T07.11.01), the notes text (T07.11.02), header and footer (E07) and the theme override
/// (chapter 08).
/// </remarks>
public sealed partial class NotesSlide : SlideBase
{
    private bool _showMasterShapes = true;
    private bool _showMasterPlaceholderAnimations = true;

    /// <summary>Initializes a detached notes slide that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the notes slide is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal NotesSlide(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.NotesSlide"/>.</summary>
    public override PageKind Kind => PageKind.NotesSlide;

    /// <summary>
    /// Gets or sets a value indicating whether the shapes of the notes master are drawn on the notes page
    /// (<c>p:notes@showMasterSp</c>, default <see langword="true"/>, FR-DOM-031).
    /// </summary>
    public bool ShowMasterShapes
    {
        get => _showMasterShapes;
        set
        {
            if (_showMasterShapes == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterShapes);
            _showMasterShapes = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the animations of the notes master's placeholders run on the notes page
    /// (<c>p:notes@showMasterPhAnim</c>, default <see langword="true"/>, FR-DOM-031).
    /// </summary>
    public bool ShowMasterPlaceholderAnimations
    {
        get => _showMasterPlaceholderAnimations;
        set
        {
            if (_showMasterPlaceholderAnimations == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterPlaceholderAnimations);
            _showMasterPlaceholderAnimations = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the slide that the notes belong to (FR-DOM-060), or <see langword="null"/> once the notes are removed.</summary>
    public Slide? Slide => Parent as Slide;

    /// <summary>Gets the text body of the body placeholder, which holds the notes, or <see langword="null"/> when the page has none.</summary>
    public TextBody? NotesText => (BodyShape() as ITextBodyOwner)?.TextBody;

    /// <summary>
    /// Gets or sets the notes as plain text, one line for each paragraph (FR-DOM-062); a line break inside a paragraph reads and writes as U+000B. The text gets
    /// <c>\n</c> between the lines; a text that is set may separate them by LF, CR LF or CR. Setting it replaces the paragraphs by ones formatted like the first run
    /// there is, and adds the body placeholder when the page has none. The call is one change.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value holds a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    public string Text
    {
        get => NotesText is { } body ? string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text.Replace('\n', '\v'))) : string.Empty;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            using var batch = ChangeBatch.Begin(this);
            TextBody body = EnsureBody();

            // SetText formats each line like the paragraph at its place, so only the one with the first run stays.
            int first = 0;
            while (first < body.Paragraphs.Count - 1 && !body.Paragraphs[first].Items.OfType<Run>().Any())
            {
                first++;
            }

            for (int i = body.Paragraphs.Count - 1; i >= 0; i--)
            {
                if (i != first)
                {
                    body.RemoveParagraphAt(i);
                    first -= i < first ? 1 : 0;
                }
            }

            body.SetText(value);
        }
    }

    /// <summary>Gets the text of the notes, and makes its placeholder and text body when the page has none.</summary>
    /// <returns>The text body.</returns>
    internal TextBody EnsureBody()
    {
        return TextBodyOwner.Ensure((ITextBodyOwner)(BodyShape() ?? NotesFactory.AddBody(this, HomePresentation.NotesMaster)));
    }

    private Shape? BodyShape()
    {
        return Shapes.Descendants().FirstOrDefault(static shape => shape is ITextBodyOwner && shape.Placeholder is { Type: PlaceholderType.Body });
    }
}
