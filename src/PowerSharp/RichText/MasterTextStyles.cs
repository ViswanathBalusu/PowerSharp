// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>
/// The text styles of a slide master (<c>p:txStyles</c>, <c>CT_SlideMasterTextStyles</c> of ECMA-376-1; spec 11 section 3.3,
/// FR-TXT-111, SR-TXT-141): the list style of titles (<c>p:titleStyle</c>), of bodies (<c>p:bodyStyle</c>) and of everything else
/// (<c>p:otherStyle</c>). The master selects one of them for each placeholder by its type (spec 11 section 6.1.6).
/// </summary>
/// <remarks>
/// The three list styles exist from the creation of the set and are never replaced and never <see langword="null"/>; a style
/// that the file does not hold reads as an empty <see cref="ListStyle"/>, and a writer leaves out an empty one (SR-TXT-141).
/// The notes text style (<c>p:notesStyle</c>) and the default text style of the presentation (<c>p:defaultTextStyle</c>) are plain
/// <see cref="ListStyle"/> members of the notes master and the presentation (FR-TXT-112). The content of <c>p:extLst</c> is
/// kept in <see cref="ModelNode.Preserved"/>.
/// </remarks>
public sealed class MasterTextStyles : ModelNode
{
    /// <summary>Initializes text styles that declare nothing, which is <c>&lt;p:txStyles/&gt;</c>. The slide master creates its own.</summary>
    internal MasterTextStyles()
    {
        Title = Adopt(new ListStyle());
        Body = Adopt(new ListStyle());
        Other = Adopt(new ListStyle());
    }

    /// <summary>Gets the list style of title placeholders (<c>p:titleStyle</c>).</summary>
    public ListStyle Title { get; }

    /// <summary>Gets the list style of body placeholders (<c>p:bodyStyle</c>).</summary>
    public ListStyle Body { get; }

    /// <summary>Gets the list style of every other text (<c>p:otherStyle</c>).</summary>
    public ListStyle Other { get; }
}
