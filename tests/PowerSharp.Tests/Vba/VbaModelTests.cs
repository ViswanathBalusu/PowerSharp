// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Reflection;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>Tests of the VBA model types (T33.02.01, IR-VBA-001, IR-VBA-002, FR-VBA-080 to FR-VBA-083).</summary>
[TestClass]
public sealed class VbaModelTests
{
    private const string StdoleLibId = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation";

    // ---- Collections: modules ----

    [TestMethod]
    public void AddStandardModule_CreatesModuleWithDefaultHeader()
    {
        var project = new VbaProject();

        VbaStandardModule module = project.Modules.AddStandardModule("Module1");

        Assert.AreEqual("Module1", module.Name);
        Assert.AreEqual(VbaModuleKind.Standard, module.Kind);
        Assert.AreEqual("Attribute VB_Name = \"Module1\"\r\n", module.SourceCode);
        Assert.IsFalse(module.IsPrivate);
        Assert.IsNull(module.DocumentModuleCookie);
        Assert.HasCount(1, project.Modules);
        Assert.AreSame(module, project.Modules[0]);
    }

    [TestMethod]
    public void AddClassModule_CreatesModuleWithClassAttributeHeader()
    {
        var project = new VbaProject();

        VbaClassModule module = project.Modules.AddClassModule("Widget");

        Assert.AreEqual(VbaModuleKind.Class, module.Kind);
        Assert.AreEqual(
            "Attribute VB_Name = \"Widget\"\r\n"
            + "Attribute VB_GlobalNameSpace = False\r\n"
            + "Attribute VB_Creatable = False\r\n"
            + "Attribute VB_PredeclaredId = False\r\n"
            + "Attribute VB_Exposed = False\r\n",
            module.SourceCode);
    }

    [TestMethod]
    public void Modules_EnumerateInInsertionOrderAndSupportFind()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Beta");
        project.Modules.AddClassModule("Alpha");
        project.Modules.AddStandardModule("Gamma");

        Assert.AreEqual("Beta,Alpha,Gamma", string.Join(',', project.Modules.Select(m => m.Name)));
        Assert.AreEqual("Alpha", project.Modules.Find("ALPHA")?.Name);
        Assert.IsNull(project.Modules.Find("Delta"));
        IEnumerable nonGeneric = project.Modules;
        Assert.AreEqual(3, nonGeneric.Cast<VbaModule>().Count());
        Assert.AreEqual(3, ((IReadOnlyList<VbaModule>)project.Modules).Count);
    }

    [TestMethod]
    public void Remove_ByName_RemovesCaseInsensitivelyAndReportsMissing()
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Module1");
        project.Modules.AddStandardModule("Module2");

        Assert.IsTrue(project.Modules.Remove("module1"));
        Assert.IsFalse(project.Modules.Remove("module1"));
        Assert.IsFalse(project.Modules.Remove("Missing"));

        Assert.HasCount(1, project.Modules);
        Assert.AreEqual("Module2", project.Modules[0].Name);
        Assert.IsNotNull(module);
    }

    [TestMethod]
    public void Remove_DocumentModule_ThrowsInvalidOperation()
    {
        var project = new VbaProject();
        project.Modules.AddLoaded(new VbaDocumentModule("ThisPresentation", "Attribute VB_Name = \"ThisPresentation\"\r\n", 0x1234));

        Assert.ThrowsExactly<InvalidOperationException>(() => project.Modules.Remove("ThisPresentation"));

        Assert.HasCount(1, project.Modules);
    }

    [TestMethod]
    public void Remove_DesignerModule_IsAllowed()
    {
        var project = new VbaProject();
        project.Modules.AddLoaded(new VbaDesignerModule("UserForm1", "Attribute VB_Name = \"UserForm1\"\r\n"));

        Assert.IsTrue(project.Modules.Remove("UserForm1"));
        Assert.IsEmpty(project.Modules);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("1Module")]
    [DataRow("_Module")]
    [DataRow("My Module")]
    [DataRow("Module-1")]
    [DataRow("Sub")]
    [DataRow("sub")]
    [DataRow("Function")]
    [DataRow("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEF")] // 32 characters
    public void AddModule_InvalidName_ThrowsArgumentException(string name)
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddStandardModule(name));
        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddClassModule(name));
        Assert.IsEmpty(project.Modules);
    }

    [TestMethod]
    public void AddModule_NullName_ThrowsArgumentNull()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.AddStandardModule(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.AddClassModule(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.Remove(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.Modules.Find(null!));
    }

    [TestMethod]
    public void AddModule_AcceptsThe31CharacterLimitAndUnicodeLetters()
    {
        var project = new VbaProject();

        project.Modules.AddStandardModule("ABCDEFGHIJKLMNOPQRSTUVWXYZABCDE"); // 31 characters
        project.Modules.AddStandardModule("Mödül_2");

        Assert.HasCount(2, project.Modules);
    }

    [TestMethod]
    public void AddModule_DuplicateNameIgnoringCase_ThrowsArgumentException()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1");

        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddStandardModule("MODULE1"));
        Assert.ThrowsExactly<ArgumentException>(() => project.Modules.AddClassModule("module1"));
        Assert.HasCount(1, project.Modules);
    }

    // ---- Source text, IR-VBA-002 ----

    [TestMethod]
    [DataRow("a\nb\nc", "a\r\nb\r\nc")]
    [DataRow("a\r\nb\r\nc", "a\r\nb\r\nc")]
    [DataRow("a\rb", "a\r\nb")]
    [DataRow("a\nb\r\nc\rd\n", "a\r\nb\r\nc\r\nd\r\n")]
    [DataRow("\n\n", "\r\n\r\n")]
    [DataRow("no breaks", "no breaks")]
    [DataRow("", "")]
    public void SourceCode_Set_StoresCrlf(string assigned, string expected)
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Module1");

        module.SourceCode = assigned;

        Assert.AreEqual(expected, module.SourceCode);
    }

    [TestMethod]
    public void SourceCode_AlreadyNormalized_KeepsTheSameInstance()
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Module1");
        string text = "Sub A()\r\nEnd Sub\r\n";

        module.SourceCode = text;

        Assert.AreSame(text, module.SourceCode);
    }

    [TestMethod]
    public void SourceCode_Null_ThrowsArgumentNull()
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Module1");

        Assert.ThrowsExactly<ArgumentNullException>(() => module.SourceCode = null!);
    }

    [TestMethod]
    public void LoadedModule_ConstructorNormalizesSourceToCrlf()
    {
        var module = new VbaStandardModule("Module1", "Sub A()\nEnd Sub\n");

        Assert.AreEqual("Sub A()\r\nEnd Sub\r\n", module.SourceCode);
    }

    // ---- Module kinds ----

    [TestMethod]
    public void ModuleSubclasses_AreSealedAndReportTheirKind()
    {
        VbaModule[] modules =
        [
            new VbaStandardModule("A", string.Empty),
            new VbaClassModule("B", string.Empty),
            new VbaDocumentModule("C", string.Empty, 7),
            new VbaDesignerModule("D", string.Empty),
        ];

        Assert.AreEqual("Standard,Class,Document,Designer", string.Join(',', modules.Select(m => m.Kind)));
        Assert.IsTrue(modules.All(m => m.GetType().IsSealed));
        Assert.AreEqual(7, modules[2].DocumentModuleCookie);
        Assert.IsNull(modules[0].DocumentModuleCookie);
        Assert.IsNull(modules[3].DocumentModuleCookie);
    }

    // ---- Change tracking (spec 33 section 6.3) ----

    [TestMethod]
    public void NewProject_IsNotEdited_AndEveryMutationMarksItEdited()
    {
        var project = new VbaProject();
        Assert.IsFalse(project.IsEdited);

        project.Modules.AddLoaded(new VbaStandardModule("Loaded", "x"));
        project.References.AddLoaded(new VbaRegisteredReference("stdole", StdoleLibId));
        Assert.IsFalse(project.IsEdited, "loading marks nothing");

        project.Modules.AddStandardModule("Added");
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.Modules.Remove("Added");
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.Modules.Find("Loaded")!.SourceCode = "changed";
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.Modules.Find("Loaded")!.SourceCode = "changed";
        Assert.IsFalse(project.IsEdited, "assigning the same text is not an edit");

        project.References[0].Name = "stdole2";
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.Name = "Renamed";
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.Description = "text";
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.HelpContextId = 3;
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.HelpFile1 = "a.chm";
        project.HelpFile2 = "b.chm";
        Assert.IsTrue(project.IsEdited);

        project.ResetEdited();
        project.HelpFile1 = "a.chm";
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void RemovedModule_NoLongerMarksTheProjectEdited()
    {
        var project = new VbaProject();
        VbaStandardModule module = project.Modules.AddStandardModule("Module1");
        project.Modules.Remove("Module1");
        project.ResetEdited();

        module.SourceCode = "detached";

        Assert.IsFalse(project.IsEdited);
    }

    // ---- Project ----

    [TestMethod]
    public void NewProject_HasDefaultsOfSpecSection3_2()
    {
        var project = new VbaProject();

        Assert.AreEqual("VBAProject", project.Name);
        Assert.AreEqual(1252, project.CodePage);
        Assert.IsTrue(project.IsVisible);
        Assert.IsFalse(project.IsLocked);
        Assert.IsNull(project.Description);
        Assert.IsNull(project.HelpFile1);
        Assert.IsNull(project.HelpFile2);
        Assert.AreEqual(0, project.HelpContextId);
        Assert.IsEmpty(project.Constants);
        Assert.IsEmpty(project.Modules);
        Assert.IsEmpty(project.References);
        Assert.IsNotNull(project.Version);
    }

    [TestMethod]
    public void Project_NameIsValidated()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new VbaProject(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new VbaProject("1Bad"));
        var project = new VbaProject("Deck_Macros");
        Assert.AreEqual("Deck_Macros", project.Name);
        Assert.ThrowsExactly<ArgumentException>(() => project.Name = "has space");
        Assert.AreEqual("Deck_Macros", project.Name);
    }

    [TestMethod]
    public void ProjectConstantAndVersion_KeepTheirValues()
    {
        var constant = new VbaProjectConstant("Win64", "1");
        var version = new VbaProjectVersion(0x49A95F46, 13);

        Assert.AreEqual("Win64", constant.Name);
        Assert.AreEqual("1", constant.Value);
        Assert.AreEqual(0x49A95F46u, version.Major);
        Assert.AreEqual((ushort)13, version.Minor);
        Assert.ThrowsExactly<ArgumentNullException>(() => new VbaProjectConstant(null!, "1"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VbaProjectConstant("A", null!));
    }

    // ---- Collections: references ----

    [TestMethod]
    public void AddRegistered_ParsesVersionAndLcidFromTheLibId()
    {
        var project = new VbaProject();

        VbaRegisteredReference reference = project.References.AddRegistered("stdole", StdoleLibId);

        Assert.AreEqual("stdole", reference.Name);
        Assert.AreEqual(StdoleLibId, reference.LibId);
        Assert.AreEqual(2u, reference.MajorVersion);
        Assert.AreEqual(0u, reference.MinorVersion);
        Assert.AreEqual(0u, reference.Lcid);
        Assert.HasCount(1, project.References);
        Assert.AreSame(reference, project.References[0]);
    }

    [TestMethod]
    public void RegisteredReference_NumbersAreHexadecimal_AndSettingLibIdUpdatesThem()
    {
        var project = new VbaProject();
        VbaRegisteredReference reference = project.References.AddRegistered("stdole", StdoleLibId);

        reference.LibId = "*\\G{2DF8D04C-5BFA-101B-BDE5-00AA0044DE52}#2.C#409#C:\\Program Files\\Office\\MSO.DLL#Microsoft Office 16.0 Object Library";

        Assert.AreEqual(2u, reference.MajorVersion);
        Assert.AreEqual(12u, reference.MinorVersion);
        Assert.AreEqual(0x409u, reference.Lcid);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("stdole2.tlb")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}")]
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb")] // no registered name
    [DataRow("*\\X{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\x.tlb#Name")] // unknown kind
    [DataRow("*\\G00020430-0000-0000-C000-000000000046#2.0#0#C:\\x.tlb#Name")] // no braces
    [DataRow("*\\G{00020430-0000-0000-C000-00000000004G}#2.0#0#C:\\x.tlb#Name")] // not hex
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2#0#C:\\x.tlb#Name")] // no minor version
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#20000.0#0#C:\\x.tlb#Name")] // major beyond 4 digits
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#123456789#C:\\x.tlb#Name")] // lcid beyond 8 digits
    [DataRow("*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\\"x.tlb#Name")] // quote in the path
    public void AddRegistered_MalformedLibId_ThrowsArgumentException(string libId)
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered("stdole", libId));
        Assert.IsEmpty(project.References);
        Assert.IsFalse(project.IsEdited);
    }

    [TestMethod]
    public void RegisteredReference_SettingMalformedLibId_ThrowsAndKeepsTheOldValue()
    {
        var project = new VbaProject();
        VbaRegisteredReference reference = project.References.AddRegistered("stdole", StdoleLibId);

        Assert.ThrowsExactly<ArgumentException>(() => reference.LibId = "nope");
        Assert.ThrowsExactly<ArgumentNullException>(() => reference.LibId = null!);

        Assert.AreEqual(StdoleLibId, reference.LibId);
    }

    [TestMethod]
    public void AddRegistered_BadName_Throws()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentNullException>(() => project.References.AddRegistered(null!, StdoleLibId));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.References.AddRegistered("a", null!));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered(string.Empty, StdoleLibId));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddRegistered("a\0b", StdoleLibId));
    }

    [TestMethod]
    public void AddProject_StoresBothIdentifiers()
    {
        var project = new VbaProject();

        VbaProjectReference reference = project.References.AddProject(
            "VBAProject1",
            "*\\CC:\\Example Path\\Example-ReferencedProject.pptm",
            "*\\CExample-ReferencedProject.pptm");

        Assert.AreEqual("VBAProject1", reference.Name);
        Assert.AreEqual("*\\CC:\\Example Path\\Example-ReferencedProject.pptm", reference.LibIdAbsolute);
        Assert.AreEqual("*\\CExample-ReferencedProject.pptm", reference.LibIdRelative);
    }

    [TestMethod]
    public void AddProject_BadArguments_Throw()
    {
        var project = new VbaProject();

        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("bad name", "*\\Ca", "*\\Ca"));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Other", "C:\\a.pptm", "*\\Ca"));
        Assert.ThrowsExactly<ArgumentException>(() => project.References.AddProject("Other", "*\\Ca", "*\\Za"));
        Assert.ThrowsExactly<ArgumentNullException>(() => project.References.AddProject("Other", null!, "*\\Ca"));
        Assert.IsEmpty(project.References);
    }

    [TestMethod]
    public void ProjectReference_SettersValidate()
    {
        var project = new VbaProject();
        VbaProjectReference reference = project.References.AddProject("Other", "*\\CC:\\a.pptm", "*\\Ca.pptm");

        reference.LibIdAbsolute = "*\\DD:\\b.pptm";
        reference.LibIdRelative = "*\\Cb.pptm";

        Assert.AreEqual("*\\DD:\\b.pptm", reference.LibIdAbsolute);
        Assert.AreEqual("*\\Cb.pptm", reference.LibIdRelative);
        Assert.ThrowsExactly<ArgumentException>(() => reference.LibIdAbsolute = "b.pptm");
        Assert.ThrowsExactly<ArgumentException>(() => reference.LibIdRelative = "*\\Eb.pptm");
    }

    [TestMethod]
    public void ControlReference_KeepsLoadedValuesAndValidatesChanges()
    {
        var project = new VbaProject();
        var guid = new Guid("896C2D83-5466-46ED-8FAE-4C3E4F85E710");
        var reference = new VbaControlReference(
            "MSForms",
            "*\\G{00000000-0000-0000-0000-000000000000}#0.0#0##",
            "*\\G{0D452EE1-E08F-101A-852E-02608C4D0BB4}#2.0#0#C:\\Windows\\System32\\FM20.DLL#Microsoft Forms 2.0 Object Library",
            guid,
            0x1234);
        project.References.AddLoaded(reference);

        Assert.AreEqual(guid, reference.OriginalTypeLib);
        Assert.AreEqual(0x1234u, reference.Cookie);
        reference.LibIdTwiddled = StdoleLibId;
        reference.LibIdExtended = StdoleLibId;
        Assert.AreEqual(StdoleLibId, reference.LibIdTwiddled);
        Assert.AreEqual(StdoleLibId, reference.LibIdExtended);
        Assert.ThrowsExactly<ArgumentException>(() => reference.LibIdTwiddled = "bad");
        Assert.ThrowsExactly<ArgumentException>(() => reference.LibIdExtended = "bad");
    }

    [TestMethod]
    public void LoadedReference_WithUnparseableLibId_IsPreservedWithZeroParts()
    {
        var reference = new VbaRegisteredReference("odd", "not a libid");

        Assert.AreEqual("not a libid", reference.LibId);
        Assert.AreEqual(0u, reference.MajorVersion);
        Assert.AreEqual(0u, reference.Lcid);
    }

    [TestMethod]
    public void Remove_Reference_RemovesByIdentity()
    {
        var project = new VbaProject();
        VbaRegisteredReference first = project.References.AddRegistered("stdole", StdoleLibId);
        VbaRegisteredReference second = project.References.AddRegistered("stdole", StdoleLibId);
        project.ResetEdited();

        Assert.IsTrue(project.References.Remove(second));
        Assert.IsTrue(project.IsEdited);
        Assert.IsFalse(project.References.Remove(second));
        Assert.IsFalse(project.References.Remove(new VbaRegisteredReference("stdole", StdoleLibId)));

        Assert.HasCount(1, project.References);
        Assert.AreSame(first, project.References[0]);
        Assert.ThrowsExactly<ArgumentNullException>(() => project.References.Remove(null!));
    }

    [TestMethod]
    public void ReferenceName_SetterValidates()
    {
        var reference = new VbaRegisteredReference("stdole", StdoleLibId);

        reference.Name = string.Empty;
        Assert.AreEqual(string.Empty, reference.Name);
        Assert.ThrowsExactly<ArgumentNullException>(() => reference.Name = null!);
        Assert.ThrowsExactly<ArgumentException>(() => reference.Name = "a\0");
    }

    // ---- API shape, IR-VBA-001 ----

    [TestMethod]
    public void PublicSurface_ListsTheTypesOfSpecSection3_2()
    {
        string[] expected =
        [
            "VbaClassModule", "VbaControlReference", "VbaDesignerModule", "VbaDocumentModule", "VbaModule",
            "VbaModuleCollection", "VbaModuleKind", "VbaProject", "VbaProjectConstant", "VbaProjectReference", "VbaProjectSignature",
            "VbaProjectVersion", "VbaReference", "VbaReferenceCollection", "VbaRegisteredReference", "VbaSignatureScheme", "VbaSignatureSet",
            "VbaStandardModule",
        ];

        string[] actual = PublicVbaTypes().Select(t => t.Name).Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void PublicSurface_CollectionsAreReadOnlyListsWithExplicitMutation()
    {
        Assert.IsTrue(typeof(IReadOnlyList<VbaModule>).IsAssignableFrom(typeof(VbaModuleCollection)));
        Assert.IsTrue(typeof(IReadOnlyList<VbaReference>).IsAssignableFrom(typeof(VbaReferenceCollection)));
        Assert.IsFalse(typeof(System.Collections.Generic.IList<VbaModule>).IsAssignableFrom(typeof(VbaModuleCollection)));
        Assert.IsFalse(typeof(System.Collections.Generic.ICollection<VbaReference>).IsAssignableFrom(typeof(VbaReferenceCollection)));
        Assert.IsTrue(typeof(VbaModuleCollection).IsSealed);
        Assert.IsTrue(typeof(VbaReferenceCollection).IsSealed);
        Assert.IsTrue(typeof(VbaProject).IsSealed);
    }

    [TestMethod]
    public void PublicSurface_BaseTypesAreAbstractAndCannotBeSubclassedOutsideTheAssembly()
    {
        foreach (Type type in new[] { typeof(VbaModule), typeof(VbaReference) })
        {
            Assert.IsTrue(type.IsAbstract, type.Name);
            ConstructorInfo[] visible = type
                .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly)
                .ToArray();
            Assert.IsEmpty(visible, type.Name);
        }

        foreach (Type type in PublicVbaTypes().Where(t => t.IsClass && t != typeof(VbaProject) && t != typeof(VbaProjectConstant) && t != typeof(VbaProjectVersion)))
        {
            Assert.IsEmpty(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public), type.Name + " has a public constructor");
        }
    }

    [TestMethod]
    public void PublicApiBaseline_ListsEveryPublicTypeAndMember()
    {
        string baselinePath = FindBaseline();
        string[] lines = File.ReadAllLines(baselinePath).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').ToArray();
        var missing = new List<string>();

        foreach (Type type in PublicVbaTypes())
        {
            string typeName = type.FullName!;
            if (!lines.Contains(typeName, StringComparer.Ordinal))
            {
                missing.Add(typeName);
            }

            foreach (MemberInfo member in type.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                string? prefix = member switch
                {
                    ConstructorInfo => typeName + "." + type.Name + "(",
                    MethodInfo { IsSpecialName: true } => null,
                    MethodInfo method => typeName + "." + method.Name + "(",
                    PropertyInfo property when property.GetIndexParameters().Length > 0 => typeName + ".this[",
                    PropertyInfo property => typeName + "." + property.Name + ".",
                    FieldInfo { IsSpecialName: true } => null,
                    FieldInfo field => typeName + "." + field.Name + " = ",
                    _ => null,
                };

                if (prefix is not null && !lines.Any(l => l.Contains(prefix, StringComparison.Ordinal)))
                {
                    missing.Add(prefix);
                }
            }
        }

        Assert.IsEmpty(missing, "Not in PublicAPI.Unshipped.txt: " + string.Join(", ", missing));
    }

    private static IEnumerable<Type> PublicVbaTypes()
    {
        // The options records and the removal policy (T33.02.02) are not model types; VbaOptionsTests covers them.
        // The request of a new signature (T33.11.01) is an option of the save; VbaSignerTests covers it.
        // The macro enumeration (T33.06.01) is a scan result, not a model type; MacroEnumeratorTests covers it.
        // The macro hyperlink resolver (T33.06.02) is a static service, not a model type; MacroHyperlinkResolverTests covers it.
        return typeof(VbaProject).Assembly.GetExportedTypes()
            .Where(t => t.Namespace == "PowerSharp.Vba" && t != typeof(VbaReadOptions) && t != typeof(VbaWriteOptions) && t != typeof(VbaRemovalPolicy)
                && t != typeof(VbaSignatureRequest) && t != typeof(VbaMacro) && t != typeof(MacroEnumerator) && t != typeof(MacroHyperlinkResolver));
    }

    private static string FindBaseline()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "src", "PowerSharp", "PublicAPI.Unshipped.txt");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("src/PowerSharp/PublicAPI.Unshipped.txt was not found above the test output folder.");
    }
}
