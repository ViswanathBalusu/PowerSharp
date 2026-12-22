// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp;

// What connectors do when their shapes move (FR-SHP-184, T09.11.07).
public sealed partial class Presentation
{
    private ConnectorUpdate _connectorUpdate = ConnectorUpdate.FollowEndpoints;

    /// <summary>
    /// Gets or sets what happens to glued connectors when their shapes are moved, resized, turned or flipped; by default they follow, in the same undo step.
    /// </summary>
    /// <remarks>It is a setting of the editing session and not content: it is not saved, and setting it changes neither <see cref="Version"/> nor the undo history.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="Shapes.ConnectorUpdate"/>.</exception>
    public ConnectorUpdate ConnectorUpdate
    {
        get => _connectorUpdate;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            _connectorUpdate = value;
        }
    }
}
