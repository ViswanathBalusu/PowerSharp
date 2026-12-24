// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>What happens to the connectors that are glued to a shape when the shape is moved, resized, turned or flipped (FR-SHP-184).</summary>
/// <remarks>When the frame of a <c>p:cxnSp</c> follows the shapes that its <c>a:stCxn</c> and <c>a:endCxn</c> name (ECMA-376 Part 1); the choice is not stored.</remarks>
public enum ConnectorUpdate
{
    /// <summary>The connector is routed again between the same connection sites and stays straight, bent or curved.</summary>
    FollowEndpoints = 0,

    /// <summary>The connector also takes the connection sites that are nearest to each other, as <see cref="Connector.Reroute"/> does.</summary>
    Reroute = 1,

    /// <summary>The connector stays where it is.</summary>
    None = 2,
}
