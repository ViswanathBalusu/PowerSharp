// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats;

namespace PowerSharp.Tests.Agent.History;

/// <summary>
/// Tests of the opt-in of history (T38.06.01, FR-AIX-040): <see cref="HistoryOptions"/>, the <c>EnableHistory</c> and <c>History</c> members
/// of <see cref="CreateOptions"/> and <see cref="LoadOptions"/>, and the <see cref="PresentationHistory"/> that <c>Presentation.History</c>
/// holds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-040")]
public sealed class HistoryOptionsTests
{
    // 64 MiB written out, so that the test does not repeat the expression of the source.
    private const long ExpectedDefaultMaxBytes = 67_108_864;

    // ---- HistoryOptions ----

    [TestMethod]
    public void Defaults_MaxBytesIs64MiB()
    {
        Assert.AreEqual(ExpectedDefaultMaxBytes, new HistoryOptions().MaxBytes);
        Assert.AreEqual(ExpectedDefaultMaxBytes, HistoryOptions.Default.MaxBytes);
        Assert.AreEqual(new HistoryOptions(), HistoryOptions.Default);
    }

    [TestMethod]
    public void Defaults_Validate_DoNotThrow()
    {
        new HistoryOptions().Validate();
        HistoryOptions.Default.Validate();
    }

    [TestMethod]
    public void With_MaxBytes_CopiesAndLeavesTheOriginalUnchanged()
    {
        HistoryOptions original = new();

        HistoryOptions changed = original with { MaxBytes = 1_000 };

        Assert.AreEqual(1_000L, changed.MaxBytes);
        Assert.AreEqual(ExpectedDefaultMaxBytes, original.MaxBytes);
        Assert.AreNotEqual(original, changed);
        Assert.AreEqual(new HistoryOptions { MaxBytes = 1_000 }, changed);
        changed.Validate();
    }

    [TestMethod]
    [DataRow(1L)]
    [DataRow(4_096L)]
    [DataRow(long.MaxValue)]
    public void Validate_MaxBytesOfOneOrMore_DoesNotThrow(long value)
    {
        new HistoryOptions { MaxBytes = value }.Validate();
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    [DataRow(long.MinValue)]
    public void Validate_MaxBytesBelowOne_ThrowsNamingTheMember(long value)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new HistoryOptions { MaxBytes = value }.Validate);

        Assert.AreEqual("MaxBytes", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "at least 1", StringComparison.Ordinal);
        StringAssert.Contains(thrown.Message, value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // ---- CreateOptions and LoadOptions ----

    [TestMethod]
    public void Options_Defaults_HistoryIsOffWithTheDefaultSettings()
    {
        Assert.IsFalse(new CreateOptions().EnableHistory);
        Assert.IsFalse(new LoadOptions().EnableHistory);
        Assert.AreSame(HistoryOptions.Default, new CreateOptions().History);
        Assert.AreSame(HistoryOptions.Default, new LoadOptions().History);
        new CreateOptions().Validate();
        new LoadOptions().Validate();
    }

    [TestMethod]
    public void Options_With_HistoryMembersCopyAndCompare()
    {
        var settings = new HistoryOptions { MaxBytes = 2_048 };

        CreateOptions create = new CreateOptions() with { EnableHistory = true, History = settings };
        LoadOptions load = new LoadOptions() with { EnableHistory = true, History = settings };

        Assert.IsTrue(create.EnableHistory);
        Assert.IsTrue(load.EnableHistory);
        Assert.AreSame(settings, create.History);
        Assert.AreSame(settings, load.History);
        Assert.AreNotEqual(new CreateOptions(), create);
        Assert.AreNotEqual(new LoadOptions(), load);
        Assert.AreEqual(create, new CreateOptions { EnableHistory = true, History = new HistoryOptions { MaxBytes = 2_048 } });
        create.Validate();
        load.Validate();
    }

    [TestMethod]
    public void Validate_NullHistory_ThrowsNamingTheMember()
    {
        ArgumentException create = Assert.Throws<ArgumentException>(new CreateOptions { History = null! }.Validate);
        ArgumentException load = Assert.Throws<ArgumentException>(new LoadOptions { History = null! }.Validate);

        Assert.AreEqual("History", create.ParamName);
        Assert.AreEqual("History", load.ParamName);
    }

    [TestMethod]
    public void Validate_InvalidHistory_ThrowsNamingHistoryAndTheInnerMember()
    {
        var invalid = new HistoryOptions { MaxBytes = 0 };

        ArgumentException create = Assert.Throws<ArgumentException>(new CreateOptions { History = invalid }.Validate);
        ArgumentException load = Assert.Throws<ArgumentException>(new LoadOptions { History = invalid }.Validate);

        Assert.AreEqual("History", create.ParamName);
        Assert.AreEqual("History", load.ParamName);
        StringAssert.Contains(create.Message, "MaxBytes", StringComparison.Ordinal);
        StringAssert.Contains(load.Message, "MaxBytes", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Validate_InvalidHistoryWithHistoryOff_StillThrows()
    {
        var options = new CreateOptions { EnableHistory = false, History = new HistoryOptions { MaxBytes = -5 } };

        ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual("History", thrown.ParamName);
    }

    // ---- Create ----

    [TestMethod]
    public void Create_WithoutEnableHistory_HasNoHistory()
    {
        using var presentation = Presentation.Create();
        using var explicitlyOff = Presentation.Create(new CreateOptions { EnableHistory = false, History = new HistoryOptions { MaxBytes = 10 } });

        Assert.IsNull(presentation.History);
        Assert.IsNull(explicitlyOff.History);
    }

    [TestMethod]
    public void Create_WithEnableHistory_HoldsHistoryWithTheDefaultBound()
    {
        using var presentation = Presentation.Create(new CreateOptions { EnableHistory = true });

        PresentationHistory? history = presentation.History;

        Assert.IsNotNull(history);
        Assert.AreEqual(ExpectedDefaultMaxBytes, history.MaxBytes);
        Assert.AreSame(HistoryOptions.Default, history.Options);
        Assert.AreSame(history, presentation.History);
        Assert.AreSame(presentation, history.Presentation);
    }

    [TestMethod]
    public void Create_WithEnableHistoryAndMaxBytes_UsesTheBound()
    {
        var settings = new HistoryOptions { MaxBytes = 12_345 };

        using var presentation = Presentation.Create(new CreateOptions { EnableHistory = true, History = settings });

        Assert.IsNotNull(presentation.History);
        Assert.AreEqual(12_345L, presentation.History.MaxBytes);
        Assert.AreSame(settings, presentation.History.Options);
    }

    [TestMethod]
    public void Create_EachPresentationHasItsOwnHistory()
    {
        var options = new CreateOptions { EnableHistory = true };

        using var first = Presentation.Create(options);
        using var second = Presentation.Create(options);

        Assert.IsNotNull(first.History);
        Assert.IsNotNull(second.History);
        Assert.AreNotSame(first.History, second.History);
    }

    [TestMethod]
    public void Create_InvalidHistoryOptions_ThrowsBeforeAnyPresentationExists()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(
            () => Presentation.Create(new CreateOptions { EnableHistory = true, History = new HistoryOptions { MaxBytes = 0 } }));

        Assert.AreEqual("History", thrown.ParamName);
    }

    [TestMethod]
    public void Create_WithHistory_DoesNotChangeTheVersion()
    {
        using var plain = Presentation.Create();
        using var withHistory = Presentation.Create(new CreateOptions { EnableHistory = true });

        Assert.AreEqual(plain.Version, withHistory.Version);
    }

    // ---- Load ----

    [TestMethod]
    public void Load_Stream_WithoutEnableHistory_HasNoHistory()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");

        using var presentation = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptx, History = new HistoryOptions { MaxBytes = 10 } }, Table(reader));

        Assert.IsNull(presentation.History);
    }

    [TestMethod]
    public void Load_Stream_WithEnableHistory_HoldsHistoryWithTheBound()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");
        var options = new LoadOptions { Format = DocumentFormat.Pptx, EnableHistory = true, History = new HistoryOptions { MaxBytes = 777 } };

        using var presentation = Presentation.Load(stream, options, Table(reader));

        Assert.AreSame(reader.LastResult, presentation);
        Assert.IsNotNull(presentation.History);
        Assert.AreEqual(777L, presentation.History.MaxBytes);
        Assert.AreSame(options.History, presentation.History.Options);
    }

    [TestMethod]
    public void Load_Stream_WithEnableHistoryOnly_UsesTheDefaultBound()
    {
        var reader = new FakePresentationReader(DocumentFormat.Odp);
        using MemoryStream stream = Utf8("x");

        using var presentation = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Odp, EnableHistory = true }, Table(reader));

        Assert.IsNotNull(presentation.History);
        Assert.AreEqual(ExpectedDefaultMaxBytes, presentation.History.MaxBytes);
    }

    [TestMethod]
    public void Load_Path_WithEnableHistory_HoldsHistory()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("deck.pptx", "x");

        using var presentation = Presentation.Load(path, new LoadOptions { EnableHistory = true, History = new HistoryOptions { MaxBytes = 99 } }, Table(reader));

        Assert.IsNotNull(presentation.History);
        Assert.AreEqual(99L, presentation.History.MaxBytes);
    }

    [TestMethod]
    public void Load_Memory_WithEnableHistory_HoldsHistory()
    {
        var reader = new FakePresentationReader(DocumentFormat.Fodp);
        byte[] bytes = Encoding.UTF8.GetBytes("x");

        using var presentation = Presentation.Load(bytes.AsMemory(), new LoadOptions { Format = DocumentFormat.Fodp, EnableHistory = true }, Table(reader));

        Assert.IsNotNull(presentation.History);
    }

    [TestMethod]
    public async Task LoadAsync_WithEnableHistory_HoldsHistoryWithTheBound()
    {
        var reader = new FakePresentationReader(DocumentFormat.Otp);
        using MemoryStream stream = Utf8("x");
        var options = new LoadOptions { Format = DocumentFormat.Otp, EnableHistory = true, History = new HistoryOptions { MaxBytes = 4_321 } };

        using Presentation presentation = await Presentation.LoadAsync(stream, options, Table(reader), CancellationToken.None);

        Assert.IsTrue(reader.Calls[0].IsAsync);
        Assert.AreSame(reader.LastResult, presentation);
        Assert.IsNotNull(presentation.History);
        Assert.AreEqual(4_321L, presentation.History.MaxBytes);
    }

    [TestMethod]
    public async Task LoadAsync_WithoutEnableHistory_HasNoHistory()
    {
        var reader = new FakePresentationReader(DocumentFormat.Otp);
        using MemoryStream stream = Utf8("x");

        using Presentation presentation = await Presentation.LoadAsync(stream, new LoadOptions { Format = DocumentFormat.Otp }, Table(reader), CancellationToken.None);

        Assert.IsNull(presentation.History);
    }

    [TestMethod]
    public void Load_InvalidHistoryOptions_ThrowsBeforeReading()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx);
        using MemoryStream stream = Utf8("x");
        var options = new LoadOptions { Format = DocumentFormat.Pptx, EnableHistory = true, History = new HistoryOptions { MaxBytes = -1 } };

        ArgumentException thrown = Assert.Throws<ArgumentException>(() => Presentation.Load(stream, options, Table(reader)));

        Assert.AreEqual("History", thrown.ParamName);
        Assert.IsEmpty(reader.Calls);
    }

    // ---- PresentationHistory ----

    [TestMethod]
    public void PresentationHistory_IsASealedClassWithoutPublicConstructor()
    {
        Type type = typeof(PresentationHistory);

        Assert.IsTrue(type.IsSealed);
        Assert.IsEmpty(type.GetConstructors());
    }

    private static FormatTable Table(FakePresentationReader reader)
    {
        return new FormatTable([reader], []);
    }

    private static MemoryStream Utf8(string text)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(text));
    }
}
