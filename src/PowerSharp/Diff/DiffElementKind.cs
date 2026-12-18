// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Diffing;

/// <summary>The kind of element that a <see cref="DiffChange"/> is about (spec 40 FR-ENH-001).</summary>
public enum DiffElementKind
{
    /// <summary>A slide.</summary>
    Slide,

    /// <summary>A slide master.</summary>
    Master,

    /// <summary>A slide layout.</summary>
    Layout,

    /// <summary>A shape of any kind, including a group, a connector, a picture and a placeholder.</summary>
    Shape,

    /// <summary>A text body, a paragraph, a run or a range of text.</summary>
    Text,

    /// <summary>A table, a row, a column or a cell.</summary>
    Table,

    /// <summary>A chart, one of its series or one of its parts.</summary>
    Chart,

    /// <summary>A media item: an image, an audio clip or a video clip.</summary>
    Media,

    /// <summary>The notes slide of a slide.</summary>
    Notes,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>A section of the slide list.</summary>
    Section,

    /// <summary>A theme or one of its schemes.</summary>
    Theme,

    /// <summary>The document properties: built-in, custom and application properties.</summary>
    Properties,
}
