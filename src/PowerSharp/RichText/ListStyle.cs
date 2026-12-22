// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>
/// A list style: an optional default level (<c>a:defPPr</c>) and nine optional level property sets (<c>a:lvl1pPr</c> to
/// <c>a:lvl9pPr</c>); <c>CT_TextListStyle</c> of ECMA-376-1, spec 11 section 3.3, FR-TXT-110 to FR-TXT-115, SR-TXT-140. It is
/// the type of the list style of a shape's text body (<c>a:lstStyle</c>), of the title, body and other styles of a slide master
/// (<see cref="MasterTextStyles"/>), of the notes text style of a notes master (<c>p:notesStyle</c>) and of the default text
/// style of a presentation (<c>p:defaultTextStyle</c>).
/// </summary>
/// <remarks>
/// <para>
/// Levels are numbered 0 to 8 here, which are <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c>. The set of a level is an ordinary
/// <see cref="ParagraphProperties"/> that declares nothing until a value is set. A level of a list style never changes which
/// level a paragraph is on: a <see cref="ParagraphProperties.Level"/> declared inside a level is kept and has no effect
/// (FR-TXT-114).
/// </para>
/// <para>
/// A list style owns its default level and its levels. Creating and clearing one records one mutation of the presentation
/// (FR-ARC-031) and marks the text body that contains the list style layout-dirty; changing a value inside a level records
/// through that level. The content of <c>a:extLst</c> is kept in <see cref="ModelNode.Preserved"/>.
/// </para>
/// </remarks>
public sealed partial class ListStyle : ModelNode
{
    /// <summary>The number of levels of a list style.</summary>
    internal const int LevelCount = 9;

    private readonly ParagraphProperties?[] _levels = new ParagraphProperties?[LevelCount];
    private ParagraphProperties? _defaultLevel;

    /// <summary>
    /// Initializes a list style that declares nothing, which is <c>&lt;a:lstStyle/&gt;</c>. List styles are created by the text
    /// bodies, masters and presentation that own them and by the format readers.
    /// </summary>
    internal ListStyle()
    {
    }

    /// <summary>
    /// Gets the default level (<c>a:defPPr</c>), which applies to a paragraph at any level that its own level does not declare
    /// (FR-TXT-110). <see langword="null"/> when the list style declares none; create it with
    /// <see cref="GetOrCreateDefaultLevel"/>.
    /// </summary>
    public ParagraphProperties? DefaultLevel => _defaultLevel;

    /// <summary>
    /// Gets a value indicating whether the list style holds no default level, no level property set and no preserved content
    /// (FR-TXT-113). A level created with <see cref="GetOrCreateLevel"/> counts as held although it declares nothing yet; clear
    /// it with <see cref="ClearLevel"/>. A writer leaves out an empty <c>a:lstStyle</c> that it may leave out (SR-TXT-141).
    /// </summary>
    public bool IsEmpty
    {
        get
        {
            if (_defaultLevel is not null || HasPreserved)
            {
                return false;
            }

            foreach (ParagraphProperties? level in _levels)
            {
                if (level is not null)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Gets the property set of a level (<c>a:lvl1pPr</c> to <c>a:lvl9pPr</c>).</summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <returns>The property set, or <see langword="null"/> when the list style declares none for the level.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 0 to 8.</exception>
    public ParagraphProperties? GetLevel(int level)
    {
        ThrowIfInvalidLevel(level);
        return _levels[level];
    }

    /// <summary>
    /// Gets the property set of a level and creates an empty one when the list style declares none. Creating it changes no
    /// effective value (FR-TXT-113): the new set declares nothing.
    /// </summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <returns>The property set, owned by this list style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 0 to 8.</exception>
    public ParagraphProperties GetOrCreateLevel(int level)
    {
        ThrowIfInvalidLevel(level);
        ParagraphProperties? existing = _levels[level];
        if (existing is not null)
        {
            return existing;
        }

        TextBody.MarkLayoutDirty(this);
        var created = new ParagraphProperties();
        SetChildAt(_levels, level, created);
        return created;
    }

    /// <summary>Gets the default level (<c>a:defPPr</c>) and creates an empty one when the list style declares none.</summary>
    /// <returns>The property set, owned by this list style.</returns>
    public ParagraphProperties GetOrCreateDefaultLevel()
    {
        if (_defaultLevel is { } existing)
        {
            return existing;
        }

        TextBody.MarkLayoutDirty(this);
        var created = new ParagraphProperties();
        SetChild(ref _defaultLevel, created);
        return created;
    }

    /// <summary>
    /// Removes the property set of a level, so that the paragraphs on it inherit that level from the next list style in the
    /// chain (FR-TXT-113). The removed set is detached and keeps its values. A level that is not declared stays as it is and
    /// records nothing.
    /// </summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 0 to 8.</exception>
    public void ClearLevel(int level)
    {
        ThrowIfInvalidLevel(level);
        if (_levels[level] is null)
        {
            return;
        }

        TextBody.MarkLayoutDirty(this);
        SetChildAt(_levels, level, null);
    }

    /// <summary>
    /// Removes the default level (<c>a:defPPr</c>). The removed set is detached and keeps its values. A list style without a
    /// default level stays as it is and records nothing.
    /// </summary>
    public void ClearDefaultLevel()
    {
        if (_defaultLevel is null)
        {
            return;
        }

        TextBody.MarkLayoutDirty(this);
        SetChild(ref _defaultLevel, null);
    }

    private static void ThrowIfInvalidLevel(int level)
    {
        if (level < 0 || level >= LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "A list style level must be from 0 to 8.");
        }
    }
}
