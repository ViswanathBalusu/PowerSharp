// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Vba;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Tests.Vba.Modules;

/// <summary>
/// Tests of <see cref="ModuleKindResolver"/> and <see cref="ProjectModuleDeclarations"/> (T33.01.04, FR-VBA-024, FR-VBA-064,
/// SR-VBA-003).
/// </summary>
[TestClass]
public sealed class ModuleKindResolverTests
{
    private const ushort Procedural = 0x21;
    private const ushort ClassLike = 0x22;

    private static readonly byte[] s_projectStream = Encoding.ASCII.GetBytes(
        "ID=\"{5A3B6AFA-0000-0000-0000-000000000000}\"\r\n"
        + "Document=ThisPresentation/&H00000000\r\n"
        + "Document=Slide1/&HABCDEF01\r\n"
        + "Module=Module1\r\n"
        + "Module=Helpers\n"
        + "Class=Class1\r"
        + "BaseClass=UserForm1\r\n"
        + "Package={AC9F2F90-E877-11CE-9F68-00AA00574A4F}\r\n"
        + "Name=\"VBAProject\"\r\n"
        + "CMG=\"AABB\"\r\n"
        + "\r\n"
        + "[Host Extender Info]\r\n"
        + "Module=NotAModule\r\n"
        + "[Workspace]\r\n"
        + "Class=NotAClass\r\n");

    // ---- The PROJECT stream lists ----

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Parse_ReadsTheFourModuleListsCaseInsensitivelyAndAcceptsEveryLineBreak()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.IsTrue(declarations.IsDocument("thispresentation"));
        Assert.IsTrue(declarations.IsDocument("Slide1"));
        Assert.IsTrue(declarations.IsStandard("MODULE1"));
        Assert.IsTrue(declarations.IsStandard("Helpers"), "A line that ends in a lone LF.");
        Assert.IsTrue(declarations.IsClass("class1"), "A line that ends in a lone CR.");
        Assert.IsTrue(declarations.IsBaseClass("UserForm1"));
        Assert.IsFalse(declarations.IsDocument("Module1"));
        Assert.IsFalse(declarations.IsStandard("Class1"));
        Assert.IsFalse(declarations.IsClass("UserForm1"));
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Parse_IgnoresTheHostSectionsAndKeysItDoesNotKnow()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.IsFalse(declarations.IsStandard("NotAModule"), "The scan stops at [Host Extender Info].");
        Assert.IsFalse(declarations.IsClass("NotAClass"), "The scan stops at [Workspace].");
        Assert.IsFalse(declarations.IsStandard("VBAProject"));
        Assert.IsFalse(declarations.IsStandard("AABB"));
    }

    [TestMethod]
    [Requirement("FR-VBA-064")]
    public void Parse_ReadsTheDocumentCookiesAsSignedHexadecimalLiterals()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.IsTrue(declarations.TryGetDocumentCookie("ThisPresentation", out int zero));
        Assert.AreEqual(0, zero);
        Assert.IsTrue(declarations.TryGetDocumentCookie("slide1", out int cookie));
        Assert.AreEqual(unchecked((int)0xABCDEF01), cookie);
        Assert.IsFalse(declarations.TryGetDocumentCookie("Module1", out _));
    }

    [TestMethod]
    [Requirement("FR-VBA-064")]
    public void Parse_TakesADocumentLineWithoutACookieOrWithAMalformedOneAsADocumentWithoutCookie()
    {
        byte[] stream = Encoding.ASCII.GetBytes("Document=A\r\nDocument=B/&HZZ\r\nDocument=C/&H123456789\r\nDocument=D/&H1F&\r\nDocument=/&H1\r\n=x\r\nNoEquals\r\n");

        var declarations = ProjectModuleDeclarations.Parse(stream, Encoding.ASCII);

        Assert.IsTrue(declarations.IsDocument("A"));
        Assert.IsTrue(declarations.IsDocument("B"));
        Assert.IsTrue(declarations.IsDocument("C"));
        Assert.IsTrue(declarations.IsDocument("D"));
        Assert.IsFalse(declarations.TryGetDocumentCookie("A", out _));
        Assert.IsFalse(declarations.TryGetDocumentCookie("B", out _));
        Assert.IsFalse(declarations.TryGetDocumentCookie("C", out _), "More than 32 bits is not a cookie.");
        Assert.IsTrue(declarations.TryGetDocumentCookie("D", out int suffixed));
        Assert.AreEqual(0x1F, suffixed, "The long-integer suffix of a VBA literal is accepted.");
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Parse_DecodesTheNamesWithTheProjectCodePage()
    {
        // 0xCF 0xF0 0xEE is U+041F U+0440 U+043E in Windows-1251.
        byte[] stream = [.. "Module="u8, 0xCF, 0xF0, 0xEE, 0x0D, 0x0A];
        Encoding windows1251 = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;

        var declarations = ProjectModuleDeclarations.Parse(stream, windows1251);

        Assert.IsTrue(declarations.IsStandard("Про"));
    }

    [TestMethod]
    public void Parse_AnEmptyStreamAndTheEmptyInstanceListNothing()
    {
        Assert.IsFalse(ProjectModuleDeclarations.Parse([], Encoding.ASCII).IsStandard("x"));
        Assert.IsFalse(ProjectModuleDeclarations.Empty.IsDocument("x"));
        Assert.IsFalse(ProjectModuleDeclarations.Empty.IsClass("x"));
        Assert.IsFalse(ProjectModuleDeclarations.Empty.IsBaseClass("x"));
        Assert.IsFalse(ProjectModuleDeclarations.Empty.TryGetDocumentCookie("x", out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => ProjectModuleDeclarations.Parse([], null!));
    }

    // ---- The kind (FR-VBA-024) ----

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Resolve_ADocumentLineMakesADocumentModuleWhateverItsTypeRecordSays()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.AreEqual(VbaModuleKind.Document, ModuleKindResolver.Resolve("ThisPresentation", ClassLike, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Document, ModuleKindResolver.Resolve("slide1", Procedural, declarations, hasDesignerStorage: true));
        Assert.AreEqual(VbaModuleKind.Document, ModuleKindResolver.Resolve("Slide1", null, declarations, hasDesignerStorage: false));
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Resolve_ABaseClassLineWithADesignerStorageMakesADesignerModule()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.AreEqual(VbaModuleKind.Designer, ModuleKindResolver.Resolve("UserForm1", ClassLike, declarations, hasDesignerStorage: true));
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Resolve_ABaseClassLineWithoutAStorageAndAStorageWithoutALineAreClasses()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("UserForm1", ClassLike, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("Class1", ClassLike, declarations, hasDesignerStorage: true));
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    [Requirement("SR-VBA-003")]
    public void Resolve_TheTypeRecordSeparatesStandardFromClassModules()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.AreEqual(VbaModuleKind.Standard, ModuleKindResolver.Resolve("Module1", Procedural, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("Class1", ClassLike, declarations, hasDesignerStorage: false));

        // The type record is binary structure and the lists are text a host edits: when they disagree the type record decides.
        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("Module1", ClassLike, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Standard, ModuleKindResolver.Resolve("Class1", Procedural, declarations, hasDesignerStorage: false));
    }

    [TestMethod]
    [Requirement("FR-VBA-024")]
    public void Resolve_WithoutATypeRecordTheListsDecideAndAnUnlistedModuleIsStandard()
    {
        var declarations = ProjectModuleDeclarations.Parse(s_projectStream, Encoding.ASCII);

        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("Class1", null, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Class, ModuleKindResolver.Resolve("UserForm1", null, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Standard, ModuleKindResolver.Resolve("Module1", null, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Standard, ModuleKindResolver.Resolve("Unlisted", null, declarations, hasDesignerStorage: false));
        Assert.AreEqual(VbaModuleKind.Standard, ModuleKindResolver.Resolve("Unlisted", 0x99, declarations, hasDesignerStorage: false));
    }

    [TestMethod]
    public void Resolve_RejectsNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleKindResolver.Resolve(null!, null, ProjectModuleDeclarations.Empty, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => ModuleKindResolver.Resolve("x", null, null!, false));
    }
}
