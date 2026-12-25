// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Binding;
using PowerSharp.Binding.Expressions;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Binds every fixture and compares what an agent reads of the result with a snapshot (T40.09.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-003")]
public sealed class BindingFixtureTests
{
    public static IEnumerable<string> Names => BindingTemplateBuilder.All.Select(static fixture => fixture.Name);

    public static IEnumerable<string> BoundNames => BindingTemplateBuilder.All.Where(static fixture => fixture.Code is null).Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void TheResult_IsTheOneOfTheSnapshot(string name)
    {
        BindingFixture fixture = Get(name);
        using Presentation template = fixture.Build();
        byte[] before = BindingDecks.Save(template);

        if (fixture.Code is { } code)
        {
            BindingException exception = Assert.ThrowsExactly<BindingException>(() => template.Bind(BindingDecks.Json(fixture.Data), fixture.Options));
            Assert.IsTrue(exception.Errors.All(error => error.Code == code), exception.Message);
            Snapshot.Match(string.Join('\n', exception.Errors.Select(static error => error.Code + " " + error.Target + " " + error.Message)), name);
        }
        else
        {
            using Presentation bound = template.Bind(BindingDecks.Json(fixture.Data), fixture.Options).Presentation;
            Snapshot.Match(bound.Describe(new DescribeOptions(DetailLevel.Content)).ToJson(), name, ".json");
        }

        CollectionAssert.AreEqual(before, BindingDecks.Save(template), "The template changed.");
    }

    [TestMethod]
    [DynamicData(nameof(BoundNames))]
    public void ASavedDeck_IsValidAndReadsTheSame(string name)
    {
        BindingFixture fixture = Get(name);
        using Presentation template = fixture.Build();
        using Presentation bound = template.Bind(BindingDecks.Json(fixture.Data), fixture.Options).Presentation;

        byte[] saved = BindingDecks.Save(bound);
        SchemaAssert.Valid(saved);
        using var reloaded = Presentation.Load(saved);

        CollectionAssert.AreEqual(saved, BindingDecks.Save(reloaded));
        Assert.AreEqual(BindingDecks.SlidesOf(bound), BindingDecks.SlidesOf(reloaded));
    }

    [TestMethod]
    public void TheFixtures_UseEveryFilter()
    {
        BindingFixture filters = Get("filters");
        using Presentation template = filters.Build();
        string text = BindingDecks.SlidesOf(template);

        foreach (string filter in BindingFilters.Names)
        {
            Assert.Contains("| " + filter, text);
        }
    }

    private static BindingFixture Get(string name)
    {
        return BindingTemplateBuilder.All.Single(fixture => fixture.Name == name);
    }
}
