// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>What a point of a SmartArt data model stands for (<c>dgm:pt@type</c>, <c>ST_PtType</c> of ECMA-376 Part 1 section 21.4.7; SR-SMA-021).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum PointType
{
    /// <summary>A node with user content (<c>node</c>), the default.</summary>
    Node = 0,

    /// <summary>An assistant node (<c>asst</c>).</summary>
    Assistant = 1,

    /// <summary>The document point, the root of the node tree (<c>doc</c>).</summary>
    Document = 2,

    /// <summary>A presentation point: one instance of a layout node (<c>pres</c>).</summary>
    Presentation = 3,

    /// <summary>The transition from a parent to a node (<c>parTrans</c>).</summary>
    ParentTransition = 4,

    /// <summary>The transition from a node to its next sibling (<c>sibTrans</c>).</summary>
    SiblingTransition = 5,

    /// <summary>A token the schema does not define; <see cref="SmartArtPoint.TypeToken"/> keeps it.</summary>
    Unknown = 6,
}

/// <summary>The tokens of the enumerations of the data model. Tokens are case-sensitive, like every XSD enumeration.</summary>
internal static class DataModelTokens
{
    // Indexed by the value of the member.
    private static readonly string[] s_pointTypes = ["node", "asst", "doc", "pres", "parTrans", "sibTrans"];
    private static readonly string[] s_connectionTypes = ["parOf", "presOf", "presParOf", "unknownRelationship"];

    // An absent attribute has the schema default, the first member.
    internal static PointType ParsePointType(string? token)
    {
        return (PointType)Parse(s_pointTypes, token);
    }

    internal static ConnectionType ParseConnectionType(string? token)
    {
        return (ConnectionType)Parse(s_connectionTypes, token);
    }

    internal static string ToToken(PointType type)
    {
        return Get(s_pointTypes, (int)type, nameof(type));
    }

    internal static string ToToken(ConnectionType type)
    {
        return Get(s_connectionTypes, (int)type, nameof(type));
    }

    private static int Parse(string[] tokens, string? token)
    {
        if (token is null)
        {
            return 0;
        }

        int index = ModelProperty.IndexOfToken(tokens, token);
        return index < 0 ? tokens.Length : index;
    }

    private static string Get(string[] tokens, int index, string paramName)
    {
        return (uint)index < (uint)tokens.Length
            ? tokens[index]
            : throw new ArgumentOutOfRangeException(paramName, index, "The value has no schema token.");
    }
}
