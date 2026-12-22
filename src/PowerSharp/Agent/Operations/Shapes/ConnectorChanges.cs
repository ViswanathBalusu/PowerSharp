// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>Finds the connectors that a change freed, glued elsewhere or routed again, so that the result of the operation names them.</summary>
internal sealed class ConnectorChanges
{
    private readonly List<(Connector Connector, State Before)> _connectors = [];

    private ConnectorChanges()
    {
    }

    public static ConnectorChanges Capture(IEnumerable<ShapeTree> trees)
    {
        var changes = new ConnectorChanges();
        foreach (ShapeTree tree in trees)
        {
            foreach (Shape shape in ShapeCollection.ListSubtrees(tree.Shapes))
            {
                if (shape is Connector connector)
                {
                    changes._connectors.Add((connector, State.Of(connector)));
                }
            }
        }

        return changes;
    }

    /// <summary>Reports the connectors that are still in a tree and differ from what they were.</summary>
    public void Report(ApplyContext context)
    {
        foreach ((Connector connector, State before) in _connectors)
        {
            if (connector.Tree is not null && State.Of(connector) != before)
            {
                context.ReportChanged(ElementRef.Of(connector));
            }
        }
    }

    private readonly record struct State(ConnectionEnd? Start, ConnectionEnd? End, DeclaredTransform? Transform, ShapeGeometry? Geometry)
    {
        public static State Of(Connector connector)
        {
            return new State(connector.Start, connector.End, connector.DeclaredTransform, connector.DeclaredGeometry);
        }
    }
}
