// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Replays the regression seeds of the PPT fuzzer (T22.27.02, FR-PPT-436, TR-PPT-007): the reader loads each file with its pictures or refuses it with one of the documented exceptions; no other
/// exception may escape.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-436")]
[Requirement("TR-PPT-007")]
public sealed class FuzzRegressionTests
{
    private static string SeedRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "fuzz", "Ppt", "seeds");
        }
    }

    [TestMethod]
    public void EverySeed_IsReadOrRefusedWithADocumentedException()
    {
        string[] files = [.. Directory.GetFiles(SeedRoot, "*.bin", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            try
            {
                using var stream = new MemoryStream(File.ReadAllBytes(file), writable: false);
                using var presentation = Presentation.Load(stream, new LoadOptions { Limits = ResourceLimits.Untrusted });
                foreach (PresentationImage image in presentation.Images)
                {
                    using Stream content = image.OpenRead();
                    content.CopyTo(Stream.Null);
                }
            }
            catch (Exception exception) when (exception is CorruptDocumentException or UnsupportedFormatException or EncryptedDocumentException or InvalidPasswordException or ResourceLimitExceededException)
            {
            }
        }
    }

    [TestMethod]
    [Description("The size of the slides is negative in the file; the title slide was made with a share of it and threw ArgumentOutOfRangeException.")]
    public void ANegativeSlideSize_GivesLayoutsOfTheDefaultSize()
    {
        using var stream = new MemoryStream(File.ReadAllBytes(Path.Combine(SeedRoot, "ppt-reader", "f9d032fbf012ce44.bin")), writable: false);
        using var presentation = Presentation.Load(stream);

        Shape[] shapes = [.. presentation.Masters.SelectMany(static master => master.Layouts).SelectMany(static layout => layout.Shapes.Shapes)];
        Assert.IsNotEmpty(shapes);
        foreach (Shape shape in shapes.Where(static shape => shape.Transform is not null))
        {
            Assert.IsLessThanOrEqualTo(presentation.SlideSize.Width, shape.GetEffectiveFrame().Value.Extent.Width);
        }
    }
}
