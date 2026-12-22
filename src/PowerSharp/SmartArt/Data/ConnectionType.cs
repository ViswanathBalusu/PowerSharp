// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>What a connection of a SmartArt data model means (<c>dgm:cxn@type</c>, <c>ST_CxnType</c> of ECMA-376 Part 1 section 21.4.7; SR-SMA-028).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum ConnectionType
{
    /// <summary>The source is the parent node of the destination (<c>parOf</c>), the default.</summary>
    ParentOf = 0,

    /// <summary>The destination is a presentation point that shows the source (<c>presOf</c>).</summary>
    PresentationOf = 1,

    /// <summary>The source is the parent of the destination in the presentation tree (<c>presParOf</c>).</summary>
    PresentationParentOf = 2,

    /// <summary>The schema's own token for a relationship without a meaning (<c>unknownRelationship</c>).</summary>
    UnknownRelationship = 3,

    /// <summary>A token the schema does not define; <see cref="SmartArtConnection.TypeToken"/> keeps it.</summary>
    Unknown = 4,
}
