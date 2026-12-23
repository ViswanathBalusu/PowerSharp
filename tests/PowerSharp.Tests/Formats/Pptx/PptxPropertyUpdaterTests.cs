// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

[TestClass]
[Requirement("FR-PPTX-261")]
public sealed class PptxPropertyUpdaterTests
{
    [TestMethod]
    public void Update_Title_ChangesOnlyTheCorePart()
    {
        byte[] deck = PptxPropertyDeck.Build();

        byte[] updated = Update(deck, static properties => properties.Core.Title = "New title");

        AssertOnlyDiffers(deck, updated, ["docProps/core.xml"], []);
        Assert.AreEqual("New title", Read(updated).Core.Title);
        Assert.AreEqual("Contoso", Read(updated).Extended.Company);
    }

    [TestMethod]
    public void Update_NothingChanged_CopiesEveryEntry()
    {
        byte[] deck = PptxPropertyDeck.Build(signed: true);

        byte[] updated = Update(deck, static _ => { });

        AssertOnlyDiffers(deck, updated, [], []);
    }

    [TestMethod]
    public void Update_AddsCustomPart_AfterDocPropsWithContentTypeAndRelationship()
    {
        byte[] deck = PptxPropertyDeck.Build();

        byte[] updated = Update(deck, static properties => properties.Custom.Set("Team", PropertyValue.From("Blue")));

        AssertOnlyDiffers(deck, updated, ["[Content_Types].xml", "_rels/.rels"], ["docProps/custom.xml"]);
        string[] names = [.. PptxPropertyDeck.Entries(updated).Select(static entry => entry.Name)];
        Assert.AreEqual(Array.IndexOf(names, "docProps/app.xml") + 1, Array.IndexOf(names, "docProps/custom.xml"));
        Assert.IsTrue(Read(updated).Custom.Contains("Team"));
    }

    [TestMethod]
    public void Update_DocumentWithoutPropertyParts_AddsThemAtTheEnd()
    {
        byte[] deck = PptxPropertyDeck.Build(coreAndApp: false);

        byte[] updated = Update(deck, static properties => properties.Core.Title = "Added");

        AssertOnlyDiffers(deck, updated, ["[Content_Types].xml", "_rels/.rels"], ["docProps/core.xml"]);
        Assert.AreEqual("docProps/core.xml", PptxPropertyDeck.Entries(updated)[^1].Name);
        Assert.AreEqual("Added", Read(updated).Core.Title);
    }

    [TestMethod]
    public void Update_IsDeterministic()
    {
        byte[] deck = PptxPropertyDeck.Build();

        CollectionAssert.AreEqual(
            Update(deck, static properties => properties.Core.Title = "Same"),
            Update(deck, static properties => properties.Core.Title = "Same"));
    }

    [TestMethod]
    public void Update_FlatOpc_SavesFlatOpc()
    {
        using var flat = new MemoryStream();
        using (var scope = new OperationScope(new LoadOptions().Limits, new LoadOptions().Diagnostics.CreateReporter()))
        {
            scope.Run(running =>
            {
                using var source = new MemoryStream(PptxPropertyDeck.Build());
                using var package = OpcPackage.Open(source, PackageReadOptions.Default, running);
                FlatOpcWriter.Write(package, flat, new PackageWriteOptions(), null, running);
            });
        }

        byte[] updated = Update(flat.ToArray(), static properties => properties.Core.Title = "Flat title");

        using var result = new MemoryStream(updated);
        PresentationInfo info = Presentation.Inspect(result);
        Assert.AreEqual(DocumentFormat.PptxFlatXml, info.Format);
        Assert.AreEqual("Flat title", info.ReadProperties().Core.Title);
    }

    private static byte[] Update(byte[] deck, Action<DocumentProperties> edit)
    {
        using var input = new MemoryStream(deck);
        using var output = new MemoryStream();
        Presentation.UpdateProperties(input, output, edit);
        return output.ToArray();
    }

    private static DocumentProperties Read(byte[] deck)
    {
        using var stream = new MemoryStream(deck);
        return Presentation.Inspect(stream).ReadProperties();
    }

    private static void AssertOnlyDiffers(byte[] before, byte[] after, string[] changed, string[] added)
    {
        var old = PptxPropertyDeck.Entries(before).ToDictionary(static entry => entry.Name, StringComparer.Ordinal);
        List<(string Name, ushort Method, uint Crc, byte[] Compressed)> now = PptxPropertyDeck.Entries(after);
        CollectionAssert.AreEqual(
            PptxPropertyDeck.Entries(before).Select(static entry => entry.Name).ToList(),
            now.Select(static entry => entry.Name).Where(name => !added.Contains(name)).ToList());
        CollectionAssert.AreEquivalent(added, now.Select(static entry => entry.Name).Where(name => !old.ContainsKey(name)).ToArray());
        foreach ((string name, ushort method, uint crc, byte[] compressed) in now)
        {
            if (!old.TryGetValue(name, out (string Name, ushort Method, uint Crc, byte[] Compressed) entry))
            {
                continue;
            }

            if (changed.Contains(name))
            {
                Assert.AreNotEqual(entry.Crc, crc, name);
                continue;
            }

            Assert.AreEqual(entry.Method, method, name);
            Assert.AreEqual(entry.Crc, crc, name);
            CollectionAssert.AreEqual(entry.Compressed, compressed, name);
        }
    }
}
