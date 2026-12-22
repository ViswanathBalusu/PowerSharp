// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
public sealed class AlgorithmParameterTests
{
    private static AlgorithmElement Algorithm(params AlgorithmParameter[] parameters)
    {
        return new AlgorithmElement { Type = AlgorithmType.Snake, Parameters = parameters };
    }

    [TestMethod]
    public void EveryParameter_HasAValueKind()
    {
        var counts = new Dictionary<ParameterValueKind, int>();
        foreach (ParameterId id in Enum.GetValues<ParameterId>())
        {
            ParameterValueKind kind = id.GetValueKind();
            counts[kind] = counts.GetValueOrDefault(kind) + 1;
        }

        Assert.AreEqual(2, counts[ParameterValueKind.WholeNumber]);
        Assert.AreEqual(7, counts[ParameterValueKind.Number]);
        Assert.AreEqual(1, counts[ParameterValueKind.Boolean]);
        Assert.AreEqual(2, counts[ParameterValueKind.ConnectorPointList]);

        // alignTx, the three pyramid node names, srcNode, dstNode and Unknown.
        Assert.AreEqual(7, counts[ParameterValueKind.Text]);
    }

    [TestMethod]
    public void TypedGetters_ReadEachValueType()
    {
        AlgorithmElement algorithm = Algorithm(
            new AlgorithmParameter(ParameterId.LinearDirection, "fromR"),
            new AlgorithmParameter(ParameterId.SpanAngle, "-180.5"),
            new AlgorithmParameter(ParameterId.StartBulletLevel, "2"),
            new AlgorithmParameter(ParameterId.RouteShortestDistance, "1"),
            new AlgorithmParameter(ParameterId.BeginPoints, "midR  bCtr"),
            new AlgorithmParameter(ParameterId.SourceNode, "box"),
            new AlgorithmParameter(ParameterId.LinearDirection, "fromT"));

        Assert.AreEqual(DiagramLinearDirection.FromRight, algorithm.GetEnum(ParameterId.LinearDirection, DiagramLinearDirection.FromLeft));
        Assert.AreEqual(-180.5, algorithm.GetDouble(ParameterId.SpanAngle, 360));
        Assert.AreEqual(2, algorithm.GetInteger(ParameterId.StartBulletLevel, 1));
        Assert.IsTrue(algorithm.GetBoolean(ParameterId.RouteShortestDistance, false));
        CollectionAssert.AreEqual(
            new[] { DiagramConnectorPoint.MiddleRight, DiagramConnectorPoint.BottomCenter },
            new List<DiagramConnectorPoint>(algorithm.GetConnectorPoints(ParameterId.BeginPoints)));
        Assert.IsTrue(algorithm.TryGetValue(ParameterId.SourceNode, out string? source));
        Assert.AreEqual("box", source);
    }

    [TestMethod]
    public void AbsentAndInvalidValues_GiveTheDefault_AndStayRaw()
    {
        AlgorithmElement algorithm = Algorithm(
            new AlgorithmParameter(ParameterId.GrowDirection, "up"),
            new AlgorithmParameter(ParameterId.StartAngle, "ninety"),
            new AlgorithmParameter(ParameterId.BreakpointFixedValue, "2.5"),
            new AlgorithmParameter(ParameterId.EndPoints, "ctr nowhere"));

        Assert.AreEqual(DiagramGrowDirection.TopLeft, algorithm.GetEnum(ParameterId.GrowDirection, DiagramGrowDirection.TopLeft));
        Assert.AreEqual(DiagramFlowDirection.Column, algorithm.GetEnum(ParameterId.FlowDirection, DiagramFlowDirection.Column));
        Assert.AreEqual(90, algorithm.GetDouble(ParameterId.StartAngle, 90));
        Assert.AreEqual(3, algorithm.GetInteger(ParameterId.BreakpointFixedValue, 3));
        Assert.IsTrue(algorithm.GetBoolean(ParameterId.RouteShortestDistance, true));
        Assert.IsEmpty(algorithm.GetConnectorPoints(ParameterId.EndPoints));
        Assert.IsEmpty(algorithm.GetConnectorPoints(ParameterId.BeginPoints));
        Assert.AreEqual("up", algorithm.Parameters[0].Value);
        Assert.IsTrue(algorithm.TryGetValue(ParameterId.StartAngle, out string? raw));
        Assert.AreEqual("ninety", raw);
    }

    [TestMethod]
    public void GetEnum_RejectsAnotherEnumeration()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Algorithm().GetEnum(ParameterId.GrowDirection, DiagramFlowDirection.Row));
    }
}
