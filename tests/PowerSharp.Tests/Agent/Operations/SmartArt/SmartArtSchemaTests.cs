// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>The contracts, exported schemas and error codes of the SmartArt operations (T18.25.01, FR-SMA-310, FR-SMA-320).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-310")]
[Requirement("FR-SMA-320")]
public sealed class SmartArtSchemaTests
{
    // The members of each operation beside op, id and as, as spec 18 section 12.3 names them; outline waits for its parser (T18.31.05).
    [TestMethod]
    [DataRow("addSmartArt", "altText,bounds,colorStyle,layout,name,nodes,outline,quickStyle,reversed,target")]
    [DataRow("setSmartArtNodes", "nodes,outline,target")]
    [DataRow("setSmartArtStyle", "colorStyle,quickStyle,target")]
    [DataRow("setSmartArtLayout", "keepNodeFormatting,layout,target")]
    [DataRow("setSmartArtReversed", "reversed,target")]
    [DataRow("setSmartArtBackground", "effects,fill,line,target")]
    [DataRow("addSmartArtNode", "children,isAssistant,position,target,text")]
    [DataRow("deleteSmartArtNode", "mode,target")]
    [DataRow("moveSmartArtNode", "parent,position,target")]
    [DataRow("promoteSmartArtNode", "target")]
    [DataRow("demoteSmartArtNode", "target")]
    [DataRow("setSmartArtNodeAssistant", "isAssistant,target")]
    [DataRow("setSmartArtNodeText", "expectText,paragraphs,target,text")]
    [DataRow("setSmartArtNodeFormat", "effects,fill,geometry,line,placement,reset,shape,target")]
    [DataRow("setSmartArtNodePicture", "image,target")]
    [DataRow("setOrgChartBranch", "branch,target")]
    [DataRow("convertSmartArtToShapes", "target")]
    [DataRow("refreshSmartArtDrawing", "target")]
    [DataRow("convertTextToSmartArt", "colorStyle,layout,quickStyle,target")]
    [DataRow("convertSmartArtToText", "includeHiddenNodes,target")]
    public void TheExportedSchema_HasTheMembersOfTheSpec(string name, string members)
    {
        JsonElement schema = OperationRegistry.Core.Operations.Single(operation => operation.Name == name).GetSchema();

        IEnumerable<string> found = schema.GetProperty("properties").EnumerateObject()
            .Select(static property => property.Name).Where(static property => property is not ("op" or "id" or "as")).Order(StringComparer.Ordinal);

        Assert.AreEqual(members, string.Join(',', found));
    }

    [TestMethod]
    public void TheNodeSpec_IsInTheSchemaOfTheTreeOperations()
    {
        string schema = OperationRegistry.Core.Operations.Single(static operation => operation.Name == "setSmartArtNodes").GetSchema().GetRawText();

        StringAssert.Contains(schema, "\"isAssistant\"");
        StringAssert.Contains(schema, "\"children\"");
    }

    [TestMethod]
    public void EveryErrorCode_HasAMessageAndAHint()
    {
        for (int number = 1801; number <= 1815; number++)
        {
            string code = FormattableString.Invariant($"PSA{number}");

            Assert.IsGreaterThan(10, PsaCodes.Format(code, null).Length, code);
            Assert.IsFalse(string.IsNullOrWhiteSpace(PsaCodes.DefaultHint(code)), code);
        }
    }
}
