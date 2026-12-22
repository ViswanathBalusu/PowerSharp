// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Shapes
{
    // Bulk formatting of the text a shape holds (spec 11 FR-TXT-242): its own body, those of the shapes of a group, table cells and SmartArt nodes.
    public abstract partial class Shape
    {
        /// <summary>
        /// Applies a patch to every run, line break, field and end-of-paragraph run properties of every text body that the shape contains: its own,
        /// those of the shapes of a group, of table cells and of SmartArt nodes (FR-TXT-242). A shape without text changes nothing. The call is one change.
        /// </summary>
        /// <param name="patch">The change.</param>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="RunFormatPatch.Clear"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value of the patch is not one that the run properties accept; nothing changes.</exception>
        public void ApplyRunFormat(RunFormatPatch patch)
        {
            BulkFormatting.Apply(this, TextScopeWalker.Bodies([this]), patch);
        }

        /// <summary>Applies a patch to the properties of every paragraph of every text body that the shape contains (FR-TXT-242). The call is one change.</summary>
        /// <param name="patch">The change.</param>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="ParagraphFormatPatch.Clear"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value of the patch is not one that the paragraph properties accept; nothing changes.</exception>
        public void ApplyParagraphFormat(ParagraphFormatPatch patch)
        {
            BulkFormatting.Apply(this, TextScopeWalker.Bodies([this]), patch);
        }
    }
}

namespace PowerSharp
{
    // Bulk formatting of the text of a slide, layout or master (spec 11 FR-TXT-242).
    public abstract partial class SlideBase
    {
        /// <summary>
        /// Applies a patch to every run, line break, field and end-of-paragraph run properties of every text body of the shapes of the page
        /// (FR-TXT-242). The notes of a slide are a page of their own and are not included. The call is one change.
        /// </summary>
        /// <param name="patch">The change.</param>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="RunFormatPatch.Clear"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value of the patch is not one that the run properties accept; nothing changes.</exception>
        public void ApplyRunFormat(RunFormatPatch patch)
        {
            BulkFormatting.Apply(this, TextScopeWalker.Bodies(Shapes.Shapes), patch);
        }

        /// <summary>Applies a patch to the properties of every paragraph of every text body of the shapes of the page (FR-TXT-242). The call is one change.</summary>
        /// <param name="patch">The change.</param>
        /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="ParagraphFormatPatch.Clear"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">A value of the patch is not one that the paragraph properties accept; nothing changes.</exception>
        public void ApplyParagraphFormat(ParagraphFormatPatch patch)
        {
            BulkFormatting.Apply(this, TextScopeWalker.Bodies(Shapes.Shapes), patch);
        }
    }
}
