// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

/// <summary>Tests of the shared exporter contract (T01.09.01, IR-ARC-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-007")]
public sealed class PageExporterTests
{
    [TestMethod]
    public void IPageExporter_IsPublicAndAdvancedInEditors()
    {
        Type type = typeof(IPageExporter);
        EditorBrowsableAttribute? attribute = type.GetCustomAttribute<EditorBrowsableAttribute>();

        Assert.IsTrue(type.IsPublic);
        Assert.AreEqual("PowerSharp.Rendering.Export", type.Namespace);
        Assert.IsNotNull(attribute);
        Assert.AreEqual(EditorBrowsableState.Advanced, attribute.State);
    }

    [TestMethod]
    public async Task FakeExporter_DrivenThroughInterface_WritesToStream()
    {
        IPageExporter exporter = new FakePageExporter();
        using var stream = new MemoryStream();
        Presentation presentation = null!; // The core offers no public way to build one yet (T01.09.02); the fake never reads it.

        exporter.Export(presentation, stream);
        await exporter.ExportAsync(presentation, stream, CancellationToken.None);

        Assert.AreEqual("fakefake", Encoding.UTF8.GetString(stream.ToArray()));
        Assert.AreEqual("fake", exporter.Format);
        Assert.IsTrue(stream.CanWrite, "An exporter does not close the stream.");
    }

    private sealed class FakePageExporter : IPageExporter
    {
        public string Format => "fake";

        public void Export(Presentation presentation, Stream output)
        {
            output.Write("fake"u8);
        }

        public async ValueTask ExportAsync(Presentation presentation, Stream output, CancellationToken cancellationToken)
        {
            await output.WriteAsync("fake"u8.ToArray(), cancellationToken);
        }
    }
}
