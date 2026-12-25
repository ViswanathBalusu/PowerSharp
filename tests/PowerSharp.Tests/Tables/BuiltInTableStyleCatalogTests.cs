// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>The catalog of the definitions of the built-in styles, and <see cref="TableStyleCollection.EnsureBuiltIn"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-060")]
[Requirement("IR-TBL-005")]
public sealed class BuiltInTableStyleCatalogTests
{
    [TestMethod]
    public void EveryStyle_HasADefinition_ThatTheGuidAndTheNameFind()
    {
        BuiltInTableStyle[] styles = Enum.GetValues<BuiltInTableStyle>();
        Assert.HasCount(74, styles);
        foreach (BuiltInTableStyle style in styles)
        {
            TableStyle definition = BuiltInTableStyleCatalog.Get(style);
            Assert.AreEqual(style, definition.BuiltIn);
            Assert.IsNotNull(definition[TableRegion.WholeTable], style.ToString());
            Assert.AreSame(definition, BuiltInTableStyleCatalog.Get(style));
            Assert.AreSame(definition, BuiltInTableStyleCatalog.Find(definition.StyleId));
            Assert.AreSame(definition, BuiltInTableStyleCatalog.Find(definition.Name.ToUpperInvariant()));
        }
    }

    [TestMethod]
    public void UnknownKeys_FindNothing()
    {
        Assert.IsNull(BuiltInTableStyleCatalog.Find(Guid.Empty));
        Assert.IsNull(BuiltInTableStyleCatalog.Find("Medium Style 9"));
    }

    [TestMethod]
    public void EnsureBuiltIn_GivesACopy_ThatEditsLeaveTheCatalogAlone()
    {
        using Presentation presentation = NewPresentation();
        TableStyle style = presentation.TableStyles.EnsureBuiltIn(BuiltInTableStyle.LightStyle1);
        TableStyle catalog = BuiltInTableStyleCatalog.Get(BuiltInTableStyle.LightStyle1);

        Assert.AreNotSame(catalog, style);
        Assert.AreSame(style, presentation.TableStyles.EnsureBuiltIn(BuiltInTableStyle.LightStyle1));
        Assert.HasCount(1, presentation.TableStyles.Where(item => item.StyleId == catalog.StyleId));
        style[TableRegion.WholeTable] = null;
        Assert.IsNotNull(catalog[TableRegion.WholeTable]);

        TableStyle mine = presentation.TableStyles.AddCustom("Mine", presentation.TableStyles.EnsureBuiltIn(BuiltInTableStyle.DarkStyle1));
        Assert.AreEqual(BuiltInTableStyleCatalog.Get(BuiltInTableStyle.DarkStyle1)[TableRegion.FirstRow], mine[TableRegion.FirstRow]);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.TableStyles.EnsureBuiltIn((BuiltInTableStyle)74));
    }
}
