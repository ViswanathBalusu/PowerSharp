// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>Damaged binary files that the robustness suite found (T35.10.04): they load, and what nothing can be written with is left out.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PptSourceDocumentTests
{
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [DataRow("KeptByNobody", "KeptByNobody", true)]
    [DataRow("KeptByNobody", "Kept:yNobody", false)]
    [DataRow("KeptByNobody", "\0eptByNobody", false)]
    public void Load_StreamWhoseNameCannotBeWritten_IsLeftOut(string name, string damaged, bool isKept)
    {
        using var saved = new MemoryStream();
        using (var deck = Presentation.Create())
        {
            _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
            deck.Save(saved, DocumentFormat.Ppt);
        }

        using var extended = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using (var file = CompoundFile.Open(new MemoryStream(saved.ToArray()), scope))
        {
            file.Root.AddStream(name).SetContent(new byte[] { 1, 2, 3 });
            file.Save(extended, new CfbWriteOptions(), scope);
        }

        byte[] data = extended.ToArray();
        int at = data.AsSpan().IndexOf(Encoding.Unicode.GetBytes(name));
        Assert.IsGreaterThan(0, at);
        Encoding.Unicode.GetBytes(damaged).CopyTo(data, at);

        using var loaded = Presentation.Load(data);
        Assert.AreEqual(isKept, loaded.PptSource?.Parts.Any(part => part.Entry.Name == name) ?? false);
        using var again = new MemoryStream();
        loaded.Save(again, DocumentFormat.Ppt);
        Assert.IsGreaterThan(0, again.Length);
    }

    [TestMethod]
    [Requirement("NFR-NFR-153")]
    public void MasterTextStyles_TypeThatDoesNotExist_HasNoStyle()
    {
        Assert.IsFalse(new MasterTextStyleSet(new TextStyleTable()).Has((PptTextType)200));
    }
}
