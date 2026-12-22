// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>A diagram written from an outline such as <c>A{B C} D</c>, each node with its transition points.</summary>
internal static class EditingDeck
{
    public static string Data(string outline, string morePoints = "", string moreConnections = "")
    {
        var points = new StringBuilder("<dgm:pt modelId=\"0\" type=\"doc\"/>");
        var connections = new StringBuilder();
        var parents = new Stack<(string Id, int Count)>();
        parents.Push(("0", 0));
        string last = "0";
        foreach (string token in outline.Replace("{", " { ", StringComparison.Ordinal).Replace("}", " } ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "{")
            {
                parents.Push((last, 0));
            }
            else if (token == "}")
            {
                _ = parents.Pop();
            }
            else
            {
                (string parent, int count) = parents.Pop();
                parents.Push((parent, count + 1));
                _ = points.Append(System.Globalization.CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{token}\"/><dgm:pt modelId=\"{token}p\" type=\"parTrans\" cxnId=\"{token}c\"/><dgm:pt modelId=\"{token}s\" type=\"sibTrans\" cxnId=\"{token}c\"/>");
                _ = connections.Append(System.Globalization.CultureInfo.InvariantCulture, $"<dgm:cxn modelId=\"{token}c\" srcId=\"{parent}\" destId=\"{token}\" srcOrd=\"{count}\" destOrd=\"0\" parTransId=\"{token}p\" sibTransId=\"{token}s\"/>");
                last = token;
            }
        }

        return "<dgm:ptLst>" + points + morePoints + "</dgm:ptLst><dgm:cxnLst>" + connections + moreConnections + "</dgm:cxnLst>";
    }

    public static SmartArtDiagram Load(string outline, out Presentation presentation, string morePoints = "", string moreConnections = "")
    {
        return new SmartArtDeck { Data = Data(outline, morePoints, moreConnections) }.LoadDiagram(out presentation);
    }

    /// <summary>Writes the tree as the outline of <see cref="Data"/>.</summary>
    public static string Outline(SmartArtNode node)
    {
        return string.Join(' ', node.Children.Select(static child => child.Children.Count == 0 ? child.ModelId : child.ModelId + "{" + Outline(child) + "}"));
    }

    public static string Outline(SmartArtDiagram diagram)
    {
        return Outline(diagram.Document);
    }

    public static string Xml(SmartArtDiagram diagram)
    {
        return DataModelWriterTests.Normalize(DataModelWriterTests.Write(diagram.Data));
    }

    public static string Violations(SmartArtDiagram diagram)
    {
        return string.Join("; ", SmartArtInvariants.Check(diagram));
    }

    /// <summary>Loads the data part that the diagram would be written to, which must need no repair.</summary>
    public static SmartArtDiagram Reload(SmartArtDiagram diagram, out Presentation presentation)
    {
        var deck = new SmartArtDeck { DataXml = DataModelWriterTests.Write(diagram.Data).ToString() };
        SmartArtDiagram reloaded = (presentation = deck.Load()) is { } loaded ? SmartArtDeck.FrameOf(loaded).Diagram : throw new InvalidOperationException();
        Assert.AreEqual(string.Empty, deck.SmartArtCodes);
        return reloaded;
    }
}
