// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the decorative flag, the creation ID and the accessible name of a shape (T09.01.05, FR-SHP-023, FR-SHP-024,
/// FR-SHP-030, SR-SHP-022).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-023")]
[Requirement("FR-SHP-024")]
[Requirement("FR-SHP-030")]
public sealed class AccessibilityPropertyTests
{
    private static readonly Guid s_seed = new("8f1d2c3b-4a59-4e6f-8a7b-9c0d1e2f3a4b");

    // ---- Fixtures ----

    private static (Presentation Presentation, AutoShape Shape) NewVersionedShape()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        var shape = new AutoShape();
        tree.Shapes.Add(shape);
        return (presentation, shape);
    }

    private static void AssertOneChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before + 1, presentation.Version);
    }

    private static void AssertNoChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- IsDecorative (FR-SHP-023, SR-SHP-022) ----

    [TestMethod]
    public void NewShape_IsNotDecorative_AndHasNoCreationId()
    {
        var shape = new AutoShape();

        Assert.IsFalse(shape.IsDecorative);
        Assert.IsNull(shape.DeclaredDecorative);
        Assert.IsNull(shape.CreationId);
    }

    [TestMethod]
    public void IsDecorative_IsIndependentOfAlternativeText()
    {
        var shape = new AutoShape { AltText = "A red arrow", AltTextTitle = "Arrow" };

        shape.IsDecorative = true;

        Assert.IsTrue(shape.IsDecorative);
        Assert.AreEqual("A red arrow", shape.AltText, "Marking a shape decorative through the typed API keeps its alternative text.");
        Assert.AreEqual("Arrow", shape.AltTextTitle);

        shape.AltText = null;
        shape.AltTextTitle = null;

        Assert.IsTrue(shape.IsDecorative, "Clearing the alternative text keeps the flag.");

        shape.AltText = "Back again";
        shape.IsDecorative = false;

        Assert.IsFalse(shape.IsDecorative);
        Assert.AreEqual("Back again", shape.AltText);
    }

    [TestMethod]
    public void IsDecorative_KeepsAnExplicitFalseReadFromAFile_AndDropsTheDeclarationWhenCleared()
    {
        var shape = new AutoShape { DeclaredDecorative = false };

        Assert.IsFalse(shape.IsDecorative);
        shape.IsDecorative = false;
        Assert.IsFalse(shape.DeclaredDecorative, "val=\"0\" read from the file is written back while the flag stays false.");

        shape.IsDecorative = true;
        Assert.IsTrue(shape.DeclaredDecorative);

        shape.IsDecorative = false;
        Assert.IsNull(shape.DeclaredDecorative, "Clearing the flag set through the API removes the declaration.");
    }

    [TestMethod]
    public void IsDecorative_RecordsOneChange_AndNoOpsRecordNothing()
    {
        (Presentation presentation, AutoShape shape) = NewVersionedShape();

        AssertOneChange(presentation, () => shape.IsDecorative = true);
        AssertNoChange(presentation, () => shape.IsDecorative = true);
        AssertOneChange(presentation, () => shape.IsDecorative = false);
        AssertNoChange(presentation, () => shape.IsDecorative = false);
        AssertOneChange(presentation, () => shape.DeclaredDecorative = false);
        AssertNoChange(presentation, () => shape.IsDecorative = false);
    }

    // ---- Creation ID (FR-SHP-024) ----

    [TestMethod]
    public void CreationIdGenerator_GivesTheSameGuidForTheSameInputs()
    {
        Guid first = CreationIdGenerator.Create(s_seed, null, 5);
        Guid second = CreationIdGenerator.Create(new Guid(s_seed.ToString()), null, 5);

        Assert.AreEqual(first, second);
        // UUID version 5 of "shapeCreationId:none/0/0/5" in the seed namespace (RFC 9562 section 5.5), computed independently.
        Assert.AreEqual(new Guid("5873691a-3364-5b80-a536-4212f10e5f3b"), first, "The value is fixed across runs and machines.");
    }

    [TestMethod]
    public void CreationIdGenerator_IsDeterministicAcrossPresentationsWithTheSameSeed()
    {
        using var first = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        using var second = Presentation.Create(new CreateOptions { IdSeed = s_seed });

        Assert.AreEqual(
            CreationIdGenerator.Create(first.Ids.Seed, null, 12),
            CreationIdGenerator.Create(second.Ids.Seed, null, 12));
    }

    [TestMethod]
    public void CreationIdGenerator_GivesDistinctGuidsForDistinctIdsAndSeeds()
    {
        HashSet<Guid> seen = [];
        for (uint id = 0; id < 1000; id++)
        {
            Assert.IsTrue(seen.Add(CreationIdGenerator.Create(s_seed, null, id)), "Duplicate for ID " + id);
        }

        Assert.AreNotEqual(
            CreationIdGenerator.Create(s_seed, null, 2),
            CreationIdGenerator.Create(new Guid("8f1d2c3b-4a59-4e6f-8a7b-9c0d1e2f3a4c"), null, 2));
    }

    [TestMethod]
    public void CreationIdGenerator_GivesRfc9562Version5Guids()
    {
        Span<byte> bytes = stackalloc byte[16];
        Assert.IsTrue(CreationIdGenerator.Create(s_seed, null, 3).TryWriteBytes(bytes, bigEndian: true, out _));

        Assert.AreEqual(0x50, bytes[6] & 0xF0, "Version 5.");
        Assert.AreEqual(0x80, bytes[8] & 0xC0, "RFC 9562 variant.");
    }

    [TestMethod]
    public void CreationId_IsSetByTheModel_AndRecordsOneChange()
    {
        (Presentation presentation, AutoShape shape) = NewVersionedShape();
        Guid id = CreationIdGenerator.Create(presentation.Ids.Seed, null, shape.Id);
        Assert.AreEqual(id, shape.CreationId, "A new shape gets it when it joins the tree.");
        AssertOneChange(presentation, () => shape.CreationId = null);

        AssertOneChange(presentation, () => shape.CreationId = id);
        AssertNoChange(presentation, () => shape.CreationId = id);

        Assert.AreEqual(id, shape.CreationId);
        Assert.IsNull(typeof(Shape).GetProperty(nameof(Shape.CreationId))!.GetSetMethod(), "The public API does not set it.");
    }

    // ---- Accessible name (FR-SHP-030) ----

    [TestMethod]
    public void GetAccessibleName_PrefersTheTitle()
    {
        var shape = new AutoShape { Name = "Rectangle 3", AltText = "A chart of sales", AltTextTitle = "Sales" };

        Assert.AreEqual("Sales", shape.GetAccessibleName());
    }

    [TestMethod]
    public void GetAccessibleName_WithoutATitle_UsesTheAlternativeText()
    {
        var shape = new AutoShape { Name = "Rectangle 3", AltText = "A chart of sales" };

        Assert.AreEqual("A chart of sales", shape.GetAccessibleName());

        shape.AltTextTitle = string.Empty;
        Assert.AreEqual("A chart of sales", shape.GetAccessibleName(), "An empty title is skipped.");

        shape.AltTextTitle = " \t";
        Assert.AreEqual("A chart of sales", shape.GetAccessibleName(), "A title of white space is skipped.");
    }

    [TestMethod]
    public void GetAccessibleName_WithoutTitleOrAlternativeText_FallsBackToTheName()
    {
        // The text-summary step sits between the alternative text and the name; it yields nothing until shapes host a
        // TextBody (T11.01.08), so a shape without text falls through to its name.
        var shape = new AutoShape { Name = "Rectangle 3" };

        Assert.IsNull(shape.GetTextSummary());
        Assert.AreEqual("Rectangle 3", shape.GetAccessibleName());

        shape.AltText = "  ";
        shape.AltTextTitle = string.Empty;
        Assert.AreEqual("Rectangle 3", shape.GetAccessibleName());
    }

    [TestMethod]
    public void GetAccessibleName_ReturnsValuesExactlyAsStored_AndAnEmptyNameLast()
    {
        var shape = new AutoShape { AltTextTitle = "  Padded title " };

        Assert.AreEqual("  Padded title ", shape.GetAccessibleName());

        var unnamed = new GroupShape();
        Assert.AreEqual(string.Empty, unnamed.GetAccessibleName());
    }

    [TestMethod]
    public void GetAccessibleName_DoesNotDependOnTheDecorativeFlag()
    {
        var shape = new Connector { Name = "Connector 4", AltText = "Flow", IsDecorative = true };

        Assert.AreEqual("Flow", shape.GetAccessibleName());
    }
}
