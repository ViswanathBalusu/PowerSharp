// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>
/// Gives the text chain the text styles that the model holds (spec 11 section 5.5, FR-TXT-111, FR-TXT-112): those of the masters, the notes master and the presentation. The nodes exist from
/// the creation of their owners, so concurrent reads are safe.
/// </summary>
internal sealed class ModelTextStyleSource : ITextStyleSource
{
    private ModelTextStyleSource()
    {
    }

    /// <summary>Gets the source, which has no state and serves every presentation.</summary>
    public static ModelTextStyleSource Instance { get; } = new();

    /// <inheritdoc/>
    public MasterTextStyles? GetMasterTextStyles(SlideMaster master)
    {
        return master.TextStyles;
    }

    /// <inheritdoc/>
    public ListStyle? GetNotesTextStyle(NotesMaster master)
    {
        return master.NotesStyle;
    }

    /// <inheritdoc/>
    public ListStyle? GetDefaultTextStyle(Presentation presentation)
    {
        return presentation.DefaultTextStyle;
    }
}
