// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;
using PowerSharp.RichText;

namespace PowerSharp
{
    // The seam between the text chain and the presentation-wide text styles.
    public sealed partial class Presentation
    {
        /// <summary>
        /// Gets or sets where the text chain finds the master, notes and default text styles: the styles of the model (<see cref="ModelTextStyleSource"/>), unless a test sets
        /// another source; <see langword="null"/> means that the presentation has none.
        /// </summary>
        internal ITextStyleSource? TextStyles { get; set; }

        /// <summary>Gets the text options that the presentation was created or loaded with (<see cref="CreateOptions.Text"/>, <see cref="LoadOptions.Text"/>).</summary>
        internal TextOptions TextOptions { get; private set; } = TextOptions.Default;

        /// <summary>Gets or sets the fonts that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>): layout and rendering use them when a call names none.</summary>
        internal FontOptions LoadedFonts { get; set; } = FontOptions.Default;
    }
}

namespace PowerSharp.RichText
{
    /// <summary>Finds the presentation-wide text styles (spec 11 section 5.5). An implementation must be safe for concurrent reads.</summary>
    internal interface ITextStyleSource
    {
        /// <summary>Gets <c>p:sldMaster/p:txStyles</c>.</summary>
        MasterTextStyles? GetMasterTextStyles(SlideMaster master);

        /// <summary>Gets <c>p:notesMaster/p:notesStyle</c>.</summary>
        ListStyle? GetNotesTextStyle(NotesMaster master);

        /// <summary>Gets <c>p:presentation/p:defaultTextStyle</c>.</summary>
        ListStyle? GetDefaultTextStyle(Presentation presentation);
    }
}
