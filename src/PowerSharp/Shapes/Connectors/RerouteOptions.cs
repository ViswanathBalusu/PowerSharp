// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>Options of <see cref="Connector.Reroute"/>.</summary>
/// <remarks>Rerouting rewrites the <c>a:xfrm</c>, <c>a:prstGeom</c>, <c>a:stCxn</c> and <c>a:endCxn</c> of a <c>p:cxnSp</c> (ECMA-376 Part 1); the options themselves are not stored.</remarks>
public sealed record RerouteOptions
{
    private readonly ConnectorRouting? _routing;

    /// <summary>
    /// Gets the kind of route to change the connector to, or <see langword="null"/> (the default) to keep its kind. A connector whose geometry is
    /// neither a line nor one of the connector presets becomes a straight one.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ConnectorRouting"/>.</exception>
    public ConnectorRouting? Routing
    {
        get => _routing;
        init
        {
            if (value is { } routing)
            {
                ModelProperty.ThrowIfUndefined(routing, nameof(Routing));
            }

            _routing = value;
        }
    }
}
