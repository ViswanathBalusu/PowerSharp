// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <content>The bytes of the fonts.</content>
public static partial class PresentationFontExtensions
{
    extension(Presentation presentation)
    {
        /// <summary>
        /// Gets the font file that text in a typeface is drawn with (FR-LYT-398): the embedded font, or the installed one. A font of a collection comes out as a file of its own.
        /// </summary>
        /// <param name="typeface">The name of the typeface.</param>
        /// <param name="bold">Whether the text is bold.</param>
        /// <param name="italic">Whether the text is italic.</param>
        /// <param name="provider">The installed fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
        /// <returns>The TrueType or OpenType font, or empty when neither the presentation nor the provider has the typeface. Of a style that the typeface does not have, it is the font that the style is made from.</returns>
        /// <exception cref="ArgumentException"><paramref name="typeface"/> is empty.</exception>
        public ReadOnlyMemory<byte> GetFontBytes(string typeface, bool bold = false, bool italic = false, IFontProvider? provider = null)
        {
            ArgumentNullException.ThrowIfNull(presentation);
            ArgumentException.ThrowIfNullOrWhiteSpace(typeface);
            IFontProvider fonts = SharedFonts.For(presentation, provider);
            return fonts.Resolve(new FontRequest(typeface, bold, italic)).Face?.GetFontProgram() ?? default;
        }
    }
}
