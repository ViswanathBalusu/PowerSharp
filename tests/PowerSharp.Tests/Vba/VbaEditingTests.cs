// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of module and reference editing (T33.04.01, FR-VBA-080 to FR-VBA-083, FR-VBA-103): the attribute headers of added
/// modules, name validation and uniqueness, the refusal to remove document modules, reference updates and clearing the project.
/// </summary>
[TestClass]
public sealed partial class VbaEditingTests
{
    private const string StdoleLibId = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation";
    private const string OfficeLibId = "*\\G{2DF8D04C-5BFA-101B-BDE5-00AA0044DE52}#2.8#0#C:\\Program Files\\Common Files\\Microsoft Shared\\OFFICE16\\MSO.DLL#Microsoft Office 16.0 Object Library";

    private static readonly string[] s_classAttributeNames = ["VB_Name", "VB_GlobalNameSpace", "VB_Creatable", "VB_PredeclaredId", "VB_Exposed"];
    private static readonly string[] s_classAttributeValues = ["\"Customer\"", "False", "False", "False", "False"];

    // One attribute line of a module header: "Attribute <name> = <value>" ([MS-OVBA] 2.2.1 grammar of module text).
    [GeneratedRegex("^Attribute (VB_[A-Za-z]+) = (.+)$")]
    private static partial Regex AttributeLine();

    // ---- FR-VBA-080: default attribute headers ----

    [TestMethod]
    public void AddStandardModule_HeaderIsOneVbNameAttributeLineEndingInCrLf()
    {
        var project = new VbaProject();

        VbaStandardModule module = project.Modules.AddStandardModule("Helpers");

        string[] lines = module.SourceCode.Split("\r\n");
        Assert.AreEqual(2, lines.Length, "one line plus the empty piece after the final CR LF");
        Assert.AreEqual(string.Empty, lines[1]);
        Match line = AttributeLine().Match(lines[0]);
        Assert.IsTrue(line.Success, lines[0]);
        Assert.AreEqual("VB_Name", line.Groups[1].Value);
        Assert.AreEqual("\"Helpers\"", line.Groups[2].Value);
        Assert.AreEqual("Attribute VB_Name = \"Helpers\"\r\n", module.SourceCode);
    }

    [TestMethod]
    public void AddClassModule_HeaderHasTheFiveAttributesInOrderWithFalseFlags()
    {
        var project = new VbaProject();

        VbaClassModule module = project.Modules.AddClassModule("Customer");

        string[] lines = module.SourceCode.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        string[] names = lines.Select(l => AttributeLine().Match(l).Groups[1].Value).ToArray();
        string[] values = lines.Select(l => AttributeLine().Match(l).Groups[2].Value).ToArray();
        CollectionAssert.AreEqual(s_classAttributeNames, names);
        CollectionAssert.AreEqual(s_classAttributeValues, values);
        Assert.IsTrue(module.SourceCode.EndsWith("\r\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AddedModuleHeader_NameAttributeEqualsTheModuleNameInItsGivenCase()
    {
        var project = new VbaProject();

        VbaStandardModule standard = project.Modules.AddStandardModule("mixedCASE_9");
        VbaClassModule cls = project.Modules.AddClassModule("CLS_a1");

        Assert.StartsWith("Attribute VB_Name = \"mixedCASE_9\"", standard.SourceCode);
        Assert.StartsWith("Attribute VB_Name = \"CLS_a1\"", cls.SourceCode);
        Assert.AreEqual("mixedCASE_9", standard.Name);
        Assert.AreEqual("CLS_a1", cls.Name);
    }

    [TestMethod]
    public void AddedModules_AreNotPrivateAndCarryNoDocumentCookie()
    {
        var project = new VbaProject();

        VbaModule standard = project.Modules.AddStandardModule("A1");
        VbaModule cls = project.Modules.AddClassModule("B1");

        Assert.IsFalse(standard.IsPrivate);
        Assert.IsFalse(cls.IsPrivate);
        Assert.IsNull(standard.DocumentModuleCookie);
        Assert.IsNull(cls.DocumentModuleCookie);
        Assert.AreEqual(VbaModuleKind.Standard, standard.Kind);
        Assert.AreEqual(VbaModuleKind.Class, cls.Kind);
    }

    [TestMethod]
    public void AddModule_AppendsAtTheEndAndMarksTheProjectEdited()
    {
        var project = new VbaProject();
        project.Modules.AddLoaded(new VbaDocumentModule("ThisPresentation", "Attribute VB_Name = \"ThisPresentation\"\r\n", 1));
        project.Modules.AddLoaded(new VbaStandardModule("Loaded", "x"));
        project.ResetEdited();

        project.Modules.AddClassModule("Added");

        Assert.AreEqual("ThisPresentation,Loaded,Added", string.Join(',', project.Modules.Select(m => m.Name)));
        Assert.IsTrue(project.IsEdited);
    }

    [TestMethod]
    public void AddedModuleSource_CanBeEditedAndIsStoredWithCrLf()
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Main");

        module.SourceCode = module.SourceCode + "Sub Hello()\nEnd Sub\n";

        Assert.AreEqual("Attribute VB_Name = \"Main\"\r\nSub Hello()\r\nEnd Sub\r\n", module.SourceCode);
    }

    // ---- FR-VBA-081: names ----

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("Mod ule")]
    [DataRow(" Module")]
    [DataRow("Module ")]
    [DataRow("Module\t")]
    [DataRow("Module\r\nAttribute VB_Exposed = True")]
    [DataRow("A\"B")]
    [DataRow("A\"\r\nAttribute VB_Name = \"B")]
    [DataRow("A.B")]
    [DataRow("A$")]
    [DataRow("A#")]
    [DataRow("A-B")]
    [DataRow("A\0")]
    [DataRow("9Lives")]
    [DataRow("_Lead")]
    [DataRow("Rem")]
    [DataRow("rem")]
    [DataRow("Nothing")]
    [DataRow("NULL")]
    [DataRow("Private")]
    [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEF")] // 32 characters
    public void AddModule_InvalidName_ThrowsArgumentExceptionAndChangesNothing(string name)
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Existing");
        project.ResetEdited();

        ArgumentException standard = Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddStandardModule(name));
        ArgumentException cls = Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddClassModule(name));

        Assert.AreEqual("name", standard.ParamName);
        Assert.AreEqual("name", cls.ParamName);
        Assert.HasCount(1, project.Modules);
        Assert.IsFalse(project.IsEdited, "a rejected name is not an edit");
    }

    [TestMethod]
    [DataRow("A")]
    [DataRow("a")]
    [DataRow("Module1")]
    [DataRow("Mod_ule_1")]
    [DataRow("Module_")]
    [DataRow("Ünder")]
    [DataRow("Straße2")]
    [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDE")] // 31 characters
    [DataRow("Sub1")] // a reserved word as a prefix is fine
    [DataRow("Selection")] // an object-library name is not a VBA keyword
    public void AddModule_ValidName_IsAccepted(string name)
    {
        var project = new VbaProject();

        VbaStandardModule module = project.Modules.AddStandardModule(name);

        Assert.AreEqual(name, module.Name);
        Assert.AreSame(module, project.Modules.Find(name));
    }

    [TestMethod]
    public void AddModule_DuplicateName_ThrowsArgumentExceptionForEveryCaseAndKind()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1");
        project.Modules.AddClassModule("Widget");
        project.ResetEdited();

        foreach (string name in new[] { "Module1", "MODULE1", "module1", "mOdUlE1", "Widget", "WIDGET" })
        {
            ArgumentException standard = Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddStandardModule(name), name);
            ArgumentException cls = Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddClassModule(name), name);
            Assert.AreEqual("name", standard.ParamName);
            Assert.AreEqual("name", cls.ParamName);
        }

        Assert.HasCount(2, project.Modules);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void AddModule_NameOfALoadedDocumentOrDesignerModule_IsADuplicate()
    {
        var project = new VbaProject();
        project.Modules.AddLoaded(new VbaDocumentModule("Slide1", "Attribute VB_Name = \"Slide1\"\r\n", 2));
        project.Modules.AddLoaded(new VbaDesignerModule("UserForm1", "Attribute VB_Name = \"UserForm1\"\r\n"));

        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddStandardModule("slide1"));
        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddClassModule("USERFORM1"));
        Assert.HasCount(2, project.Modules);
    }

    [TestMethod]
    public void AddModule_NamesAreUniquePerProject()
    {
        var first = new VbaProject();
        var second = new VbaProject();

        first.Modules.AddStandardModule("Shared");
        second.Modules.AddStandardModule("Shared");

        Assert.HasCount(1, first.Modules);
        Assert.HasCount(1, second.Modules);
        Assert.AreNotSame(first.Modules[0], second.Modules[0]);
    }

    [TestMethod]
    public void AddModule_NullName_ThrowsArgumentNullException()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.AddStandardModule(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.AddClassModule(null!));
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void VbaProject_NameFollowsTheSameRules()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new VbaProject("Sub"));
        Assert.ThrowsExactly<ArgumentException>(() => new VbaProject("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEF"));
        Assert.AreEqual("Macros", new VbaProject("Macros").Name);
    }

    // ---- FR-VBA-082: removal ----

    [TestMethod]
    public void Remove_StandardAndClassModules_RemovesThemAndKeepsTheOrderOfTheRest()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("A1");
        project.Modules.AddClassModule("B1");
        project.Modules.AddStandardModule("C1");
        project.Modules.AddClassModule("D1");
        project.ResetEdited();

        Assert.IsTrue(project.Modules.Remove("B1"));
        Assert.IsTrue(project.IsEdited);
        Assert.IsTrue(project.Modules.Remove("d1"));

        Assert.AreEqual("A1,C1", string.Join(',', project.Modules.Select(m => m.Name)));
        Assert.IsNull(project.Modules.Find("B1"));
        Assert.AreSame(project.Modules[1], project.Modules.Find("C1"));
    }

    [TestMethod]
    public void Remove_UnknownName_ReturnsFalseAndIsNotAnEdit()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("A1");
        project.ResetEdited();

        Assert.IsFalse(project.Modules.Remove("Nope"));
        Assert.IsFalse(project.Modules.Remove(string.Empty));

        Assert.HasCount(1, project.Modules);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    [DataRow("ThisPresentation")]
    [DataRow("thispresentation")]
    [DataRow("THISPRESENTATION")]
    public void Remove_DocumentModule_ThrowsInvalidOperationAndKeepsTheModule(string name)
    {
        var project = new VbaProject();
        VbaDocumentModule document = new("ThisPresentation", "Attribute VB_Name = \"ThisPresentation\"\r\nSub X()\r\nEnd Sub\r\n", 0x10);
        project.Modules.AddLoaded(document);
        project.Modules.AddStandardModule("Other");
        project.ResetEdited();

        Assert.ThrowsExactly<InvalidOperationException>(() => project.Modules.Remove(name));

        Assert.HasCount(2, project.Modules);
        Assert.AreSame(document, project.Modules[0]);
        Assert.AreSame(document, project.Modules.Find("ThisPresentation"));
        Assert.IsFalse(project.IsEdited, "a refused removal changes nothing");
        document.SourceCode = "changed";
        Assert.IsTrue(project.IsEdited, "the refused module is still attached to the project");
    }

    [TestMethod]
    public void Remove_EveryDocumentModuleOfAProject_IsRefused()
    {
        var project = new VbaProject();
        project.Modules.AddLoaded(new VbaDocumentModule("ThisPresentation", string.Empty, 1));
        project.Modules.AddLoaded(new VbaDocumentModule("Slide1", string.Empty, 2));
        project.Modules.AddLoaded(new VbaDocumentModule("Slide2", string.Empty, 3));

        foreach (string name in new[] { "Slide2", "ThisPresentation", "Slide1" })
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => project.Modules.Remove(name), name);
        }

        Assert.HasCount(3, project.Modules);
    }

    [TestMethod]
    public void Remove_DesignerModule_IsAllowedAndDetachesIt()
    {
        var project = new VbaProject();
        var form = new VbaDesignerModule("UserForm1", "Attribute VB_Name = \"UserForm1\"\r\n");
        project.Modules.AddLoaded(form);
        project.ResetEdited();

        Assert.IsTrue(project.Modules.Remove("UserForm1"));

        Assert.IsEmpty(project.Modules);
        Assert.IsTrue(project.IsEdited);
        project.ResetEdited();
        form.SourceCode = "detached";
        Assert.IsFalse(project.IsEdited, "a removed module no longer reports to the project");
    }

    [TestMethod]
    public void Remove_ThenAddSameName_IsAllowedAndYieldsAFreshModule()
    {
        var project = new VbaProject();
        VbaModule old = project.Modules.AddStandardModule("Reused");
        old.SourceCode = old.SourceCode + "' old body\r\n";

        Assert.IsTrue(project.Modules.Remove("Reused"));
        VbaClassModule replacement = project.Modules.AddClassModule("reused");

        Assert.AreNotSame(old, replacement);
        Assert.AreEqual("reused", replacement.Name);
        Assert.IsFalse(replacement.SourceCode.Contains("old body", StringComparison.Ordinal));
        Assert.HasCount(1, project.Modules);
    }

    [TestMethod]
    public void Remove_NullName_ThrowsArgumentNullException()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.Remove(null!));
    }

    [TestMethod]
    public void ModuleIndexer_OutOfRange_ThrowsArgumentOutOfRange()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("A1");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = project.Modules[1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = project.Modules[-1]);
    }

    // ---- FR-VBA-083: references ----

    [TestMethod]
    public void AddReferences_AppendInOrderAndMarkTheProjectEdited()
    {
        var project = new VbaProject();
        project.References.AddLoaded(new VbaRegisteredReference("stdole", StdoleLibId));
        project.ResetEdited();

        VbaRegisteredReference office = project.References.AddRegistered("Office", OfficeLibId);
        Assert.IsTrue(project.IsEdited);
        project.ResetEdited();
        VbaProjectReference other = project.References.AddProject("Other", "*\\CC:\\Decks\\Other.pptm", "*\\COther.pptm");

        Assert.IsTrue(project.IsEdited);
        Assert.AreEqual("stdole,Office,Other", string.Join(',', project.References.Select(r => r.Name)));
        Assert.AreSame(office, project.References[1]);
        Assert.AreSame(other, project.References[2]);
        Assert.AreEqual(2u, office.MajorVersion);
        Assert.AreEqual(8u, office.MinorVersion);
    }

    [TestMethod]
    public void AddRegistered_AcceptsMacintoshKindAndEmptyPath()
    {
        var project = new VbaProject();

        VbaRegisteredReference mac = project.References.AddRegistered(
            "MacLib",
            "*\\H{00020430-0000-0000-C000-000000000046}#2.0#409#Macintosh HD:Lib#Mac Library");
        VbaRegisteredReference unresolved = project.References.AddRegistered(
            "NoPath",
            "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0##Library Without Path");

        Assert.AreEqual(0x409u, mac.Lcid);
        Assert.AreEqual(0u, unresolved.Lcid);
        Assert.HasCount(2, project.References);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("stdole2.tlb")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb\0#Name")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#x.0#0#C:\\x.tlb#Name")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#-1#C:\\x.tlb#Name")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb#Name\0")]
    [DataRow("{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb#Name")]
    public void AddRegistered_MalformedLibId_ThrowsArgumentExceptionAndChangesNothing(string libId)
    {
        var project = new VbaProject();

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered("lib", libId));

        Assert.AreEqual("libId", ex.ParamName);
        Assert.IsEmpty(project.References);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void AddRegistered_LibIdNameLongerThan255Characters_IsRejected()
    {
        var project = new VbaProject();
        string prefix = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb#";

        project.References.AddRegistered("ok", prefix + new string('n', 255));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered("long", prefix + new string('n', 256)));

        Assert.HasCount(1, project.References);
    }

    [TestMethod]
    public void AddProject_MalformedIdentifier_ThrowsArgumentException()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Other", "*Ca", "*\\Ca"));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Other", "*\\Ca", "*\\Ea"));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Other", "*\\Ca\0", "*\\Ca"));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Sub", "*\\Ca", "*\\Ca"));
        Assert.IsEmpty(project.References);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void Remove_Reference_UpdatesTheListAndDetachesTheReference()
    {
        var project = new VbaProject();
        VbaRegisteredReference stdole = project.References.AddRegistered("stdole", StdoleLibId);
        VbaRegisteredReference office = project.References.AddRegistered("Office", OfficeLibId);
        VbaProjectReference other = project.References.AddProject("Other", "*\\CC:\\a.pptm", "*\\Ca.pptm");
        project.ResetEdited();

        Assert.IsTrue(project.References.Remove(office));

        Assert.IsTrue(project.IsEdited);
        Assert.AreEqual("stdole,Other", string.Join(',', project.References.Select(r => r.Name)));
        Assert.AreSame(stdole, project.References[0]);
        Assert.AreSame(other, project.References[1]);
        project.ResetEdited();
        office.Name = "Detached";
        Assert.IsFalse(project.IsEdited, "a removed reference no longer reports to the project");
    }

    [TestMethod]
    public void Remove_ReferenceOfAnotherProject_ReturnsFalseAndChangesNothing()
    {
        var project = new VbaProject();
        var elsewhere = new VbaProject();
        project.References.AddRegistered("stdole", StdoleLibId);
        VbaRegisteredReference foreign = elsewhere.References.AddRegistered("stdole", StdoleLibId);
        project.ResetEdited();
        elsewhere.ResetEdited();

        Assert.IsFalse(project.References.Remove(foreign));

        Assert.HasCount(1, project.References);
        Assert.HasCount(1, elsewhere.References);
        Assert.IsFalse(project.IsEdited);
        Assert.IsFalse(elsewhere.IsEdited);
    }

    [TestMethod]
    public void Remove_LoadedControlReference_IsAllowed()
    {
        var project = new VbaProject();
        var control = new VbaControlReference(
            "MSForms",
            "*\\G{00000000-0000-0000-0000-000000000000}#0.0#0##",
            OfficeLibId,
            Guid.NewGuid(),
            7);
        project.References.AddLoaded(control);
        project.ResetEdited();

        Assert.IsTrue(project.References.Remove(control));

        Assert.IsEmpty(project.References);
        Assert.IsTrue(project.IsEdited);
    }

    [TestMethod]
    public void ReferenceEdits_UpdateTheReferenceAndMarkTheProjectEdited()
    {
        var project = new VbaProject();
        VbaRegisteredReference registered = project.References.AddRegistered("stdole", StdoleLibId);
        VbaProjectReference other = project.References.AddProject("Other", "*\\CC:\\a.pptm", "*\\Ca.pptm");
        project.ResetEdited();

        registered.LibId = OfficeLibId;

        Assert.IsTrue(project.IsEdited);
        Assert.AreEqual(OfficeLibId, registered.LibId);
        Assert.AreEqual(8u, registered.MinorVersion);

        project.ResetEdited();
        registered.LibId = OfficeLibId;
        Assert.IsFalse(project.IsEdited, "assigning the same identifier is not an edit");

        other.LibIdRelative = "*\\Cb.pptm";
        Assert.IsTrue(project.IsEdited);
        Assert.AreEqual("*\\Cb.pptm", other.LibIdRelative);
        Assert.AreEqual("*\\CC:\\a.pptm", other.LibIdAbsolute);
    }

    [TestMethod]
    public void ReferenceEdits_RejectedValues_KeepTheOldValueAndDoNotMarkTheProject()
    {
        var project = new VbaProject();
        VbaRegisteredReference registered = project.References.AddRegistered("stdole", StdoleLibId);
        project.ResetEdited();

        Assert.ThrowsExactly<ArgumentException>(() => registered.LibId = "*\\G{broken}#1.0#0##x");
        Assert.ThrowsExactly<ArgumentException>(() => registered.Name = "bad\0name");

        Assert.AreEqual(StdoleLibId, registered.LibId);
        Assert.AreEqual("stdole", registered.Name);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void AddRegistered_EmptyOrNullName_IsRejected()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered(string.Empty, StdoleLibId));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered("a\0", StdoleLibId));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.References.AddRegistered(null!, StdoleLibId));
        Assert.IsEmpty(project.References);
    }

    [TestMethod]
    public void ReferenceIndexer_OutOfRange_ThrowsArgumentOutOfRange()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = project.References[0]);
    }

    // ---- FR-VBA-103: clearing the project ----

    [TestMethod]
    public void VbaProjectNull_RemovesTheProjectWithItsEditedModules()
    {
        var presentation = new Presentation();
        VbaProject project = presentation.EnsureVbaProject();
        project.Modules.AddStandardModule("Main");
        project.References.AddRegistered("stdole", StdoleLibId);

        presentation.VbaProject = null;

        Assert.IsNull(presentation.VbaProject);
        Assert.IsFalse(presentation.RemoveVbaProject(), "nothing left to remove");
        Assert.HasCount(1, project.Modules, "the dropped project object itself is untouched");
    }

    [TestMethod]
    public void RemoveVbaProject_ReturnsTrueOnceAndAMacroFreeDeckStaysMacroFree()
    {
        var presentation = new Presentation();
        presentation.EnsureVbaProject().Modules.AddClassModule("Widget");

        Assert.IsTrue(presentation.RemoveVbaProject());

        Assert.IsNull(presentation.VbaProject);
        Assert.IsFalse(presentation.RemoveVbaProject());
        Assert.IsNull(presentation.VbaProject);
    }

    [TestMethod]
    public void EnsureVbaProject_AfterRemoval_CreatesAFreshEmptyProject()
    {
        var presentation = new Presentation();
        VbaProject first = presentation.EnsureVbaProject();
        first.Modules.AddStandardModule("Main");
        presentation.RemoveVbaProject();

        VbaProject second = presentation.EnsureVbaProject();

        Assert.AreNotSame(first, second);
        Assert.IsEmpty(second.Modules);
        Assert.IsEmpty(second.References);
        Assert.AreEqual("VBAProject", second.Name);
        Assert.IsFalse(second.IsEdited);
    }

    [TestMethod]
    public void VbaProject_AssignedProject_CanBeEditedThroughThePresentation()
    {
        var presentation = new Presentation();
        presentation.VbaProject = new VbaProject("Deck");

        presentation.VbaProject!.Modules.AddStandardModule("Main");
        presentation.VbaProject.References.AddRegistered("stdole", StdoleLibId);

        Assert.AreEqual("Deck", presentation.VbaProject.Name);
        Assert.HasCount(1, presentation.VbaProject.Modules);
        Assert.HasCount(1, presentation.VbaProject.References);
        Assert.IsTrue(presentation.VbaProject.IsEdited);
    }
}
