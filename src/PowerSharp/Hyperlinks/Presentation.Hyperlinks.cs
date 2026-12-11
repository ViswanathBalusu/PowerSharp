// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The hyperlink query of the presentation (spec 07 section 3.4, T07.07.04, FR-DOM-224). A separate file keeps it with the
// hyperlink code; the query of a single page is a member of SlideBase.
public sealed partial class Presentation
{
    /// <summary>
    /// Gets the query over the hyperlinks of every page: slides, masters, layouts, the notes master and the handout master
    /// (FR-DOM-224). It reads the model whenever it is enumerated.
    /// </summary>
    public HyperlinkQuery Hyperlinks => new(this);
}
