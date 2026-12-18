// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Writer;

namespace PowerSharp.Vba;

/// <summary>
/// An embedded VBA project: its name, modules, references and project properties, held as data. PowerSharp
/// never compiles or runs VBA (FR-VBA-182).
/// </summary>
/// <remarks>
/// <para>
/// A project without macros is <see langword="null"/> on the presentation (FR-VBA-003). Editing a module, a
/// reference or a property marks the project as edited, which switches the writer from a verbatim copy to a
/// source-only write (spec 33 section 6.3).
/// </para>
/// <para>
/// This type does not yet derive from the model node base type of spec 01 (E01 S01.04 is not implemented), and
/// <c>Signatures</c> and <c>Analyze</c> of spec section 3.2 follow with the stories that implement them.
/// <see cref="ToBinary()"/> always rebuilds the project source-only; the verbatim copy of an unchanged project
/// (FR-VBA-086) follows with T33.04.03.
/// </para>
/// </remarks>
public sealed class VbaProject
{
    /// <summary>The code page of a new project (FR-VBA-087): Windows-1252.</summary>
    private const int DefaultCodePage = 1252;

    private const string DefaultName = "VBAProject";

    private static readonly IReadOnlyList<VbaProjectConstant> s_noConstants = [];

    private string _name;
    private string? _description;
    private string? _helpFile1;
    private string? _helpFile2;
    private int _helpContextId;

    /// <summary>Initializes a new instance of the <see cref="VbaProject"/> class with the default name <c>VBAProject</c>
    /// and code page 1252 (FR-VBA-003, FR-VBA-087).</summary>
    public VbaProject()
        : this(DefaultName)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VbaProject"/> class with the code page 1252.</summary>
    /// <param name="name">The project name: a VBA identifier of at most 31 characters that is not a reserved word.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid project name.</exception>
    public VbaProject(string name)
    {
        VbaIdentifier.ThrowIfInvalid(name, nameof(name));
        _name = name;
        CodePage = DefaultCodePage;
        Version = new VbaProjectVersion(1, 0);
        Constants = s_noConstants;
        IsVisible = true;
        Modules = new VbaModuleCollection(this);
        References = new VbaReferenceCollection(this);
    }

    /// <summary>Gets or sets the project name (<c>PROJECTNAME</c>), a VBA identifier.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not a valid project name.</exception>
    public string Name
    {
        get => _name;
        set
        {
            VbaIdentifier.ThrowIfInvalid(value, nameof(value));
            if (!string.Equals(value, _name, StringComparison.Ordinal))
            {
                _name = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Gets the modules of the project.</summary>
    public VbaModuleCollection Modules { get; }

    /// <summary>Gets the references of the project.</summary>
    public VbaReferenceCollection References { get; }

    /// <summary>Gets the code page of the project (<c>PROJECTCODEPAGE</c>), which decodes and encodes its MBCS strings.</summary>
    public int CodePage { get; internal set; }

    /// <summary>Gets the project version (<c>PROJECTVERSION</c>).</summary>
    public VbaProjectVersion Version { get; internal set; }

    /// <summary>Gets or sets the project description (<c>PROJECTDOCSTRING</c>), or <see langword="null"/>.</summary>
    public string? Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    /// <summary>Gets or sets the first help file path (<c>PROJECTHELPFILEPATH</c>), or <see langword="null"/>.</summary>
    public string? HelpFile1
    {
        get => _helpFile1;
        set => SetProperty(ref _helpFile1, value);
    }

    /// <summary>Gets or sets the second help file path (<c>PROJECTHELPFILEPATH</c>), or <see langword="null"/>.</summary>
    public string? HelpFile2
    {
        get => _helpFile2;
        set => SetProperty(ref _helpFile2, value);
    }

    /// <summary>Gets or sets the help context identifier (<c>PROJECTHELPCONTEXT</c>).</summary>
    public int HelpContextId
    {
        get => _helpContextId;
        set
        {
            if (value != _helpContextId)
            {
                _helpContextId = value;
                MarkEdited();
            }
        }
    }

    /// <summary>Gets the conditional compilation constants of the project (<c>PROJECTCONSTANTS</c>).</summary>
    public IReadOnlyList<VbaProjectConstant> Constants { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the project is locked for viewing: the protection values
    /// (<c>CMG</c>, <c>DPB</c>, <c>GC</c>) are present. The state is preserved and never cracked, and the source
    /// of a locked project can still be read (FR-VBA-061).
    /// </summary>
    public bool IsLocked { get; internal set; }

    /// <summary>Gets a value indicating whether the project is visible in the host (the <c>PROJECT</c> stream visibility state).</summary>
    public bool IsVisible { get; internal set; }

    /// <summary>
    /// Gets or sets the compound file the project was read from and the entries of it that chapter 33 does not map, or
    /// <see langword="null"/> for a project that was created in memory (FR-VBA-005). Set by <see cref="VbaProjectReader"/>.
    /// </summary>
    internal VbaProjectStorage? Storage { get; set; }

    /// <summary>
    /// Gets or sets what the project was read from that the public model does not hold and the writer needs to put back (the
    /// <c>dir</c> records, the <c>PROJECT</c> stream and the preserved entries), or <see langword="null"/> for a project that was created
    /// in memory or whose storage was not read yet. Set by <see cref="VbaProjectLoader"/>.
    /// </summary>
    internal VbaLoadedProject? Loaded { get; set; }

    /// <summary>
    /// Reads a project from the bytes of its compound file (<c>vbaProject.bin</c>, or the PPT <c>VbaProjectStg</c> storage saved as a
    /// compound file): its properties, references and modules with their source, and the entries chapter 33 preserves
    /// (IR-VBA-004, FR-VBA-088). The project is unchanged when it is returned. Nothing is compiled or run.
    /// </summary>
    /// <param name="data">The bytes of the compound file. They are not kept: the project owns copies of what it needs.</param>
    /// <param name="options">The read options, or <see langword="null"/> for <see cref="VbaReadOptions.Default"/>.</param>
    /// <returns>The project.</returns>
    /// <exception cref="CorruptDocumentException">
    /// The bytes are not a compound file (PS0671), hold no <c>VBA/dir</c> stream (PS3303), or a stream of the project is corrupt
    /// (PS3301, PS3303).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A limit of spec 33 FR-VBA-180 or of the compound file is exceeded (PS0511).</exception>
    public static VbaProject FromBinary(ReadOnlyMemory<byte> data, VbaReadOptions? options = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return VbaProjectLoader.FromBinary(data, options ?? VbaReadOptions.Default, scope);
    }

    /// <summary>
    /// Returns the bytes of the project's compound file, exactly what a writer embeds as <c>vbaProject.bin</c> (FR-VBA-084,
    /// FR-VBA-088). The project is written source-only: the module streams hold the compressed source at <c>TextOffset</c> 0 and the
    /// <c>_VBA_PROJECT</c> stream is the version stub that makes the host recompile (FR-VBA-085). The same project gives the same bytes
    /// (FR-VBA-089).
    /// </summary>
    /// <returns>The bytes.</returns>
    /// <exception cref="FeatureNotSupportedException">
    /// A module source, a module name or another string that is stored only in the project code page holds a character that code page
    /// cannot encode (PS3305).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The project has more modules or larger sources than spec 33 FR-VBA-180 allows (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The project was loaded lazily and its stored streams are corrupt (PS3301, PS3303).</exception>
    /// <exception cref="InvalidOperationException">
    /// A preserved entry of a damaged stored project has a name that a compound file cannot hold (spec 06 FR-PKG-364).
    /// </exception>
    public byte[] ToBinary()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return ToBinary(scope);
    }

    /// <summary>Returns the bytes of the project's compound file, reporting to the scope's diagnostics.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The bytes.</returns>
    internal byte[] ToBinary(OperationScope scope)
    {
        return VbaProjectWriter.Write(this, scope);
    }

    /// <summary>
    /// Sets the properties read from a stored project without the name rules and without marking the project as edited.
    /// </summary>
    /// <param name="name">The project name, or <see langword="null"/> or empty to keep the current one.</param>
    /// <param name="codePage">The code page.</param>
    /// <param name="version">The version, or <see langword="null"/> to keep the current one.</param>
    /// <param name="description">The description.</param>
    /// <param name="helpFile1">The first help file path.</param>
    /// <param name="helpFile2">The second help file path.</param>
    /// <param name="helpContextId">The help context identifier.</param>
    /// <param name="constants">The conditional compilation constants.</param>
    internal void SetLoadedProperties(
        string? name,
        int codePage,
        VbaProjectVersion? version,
        string? description,
        string? helpFile1,
        string? helpFile2,
        int helpContextId,
        IReadOnlyList<VbaProjectConstant> constants)
    {
        if (!string.IsNullOrEmpty(name))
        {
            _name = name;
        }

        CodePage = codePage;
        Version = version ?? Version;
        _description = description;
        _helpFile1 = helpFile1;
        _helpFile2 = helpFile2;
        _helpContextId = helpContextId;
        Constants = constants;
    }

    /// <summary>
    /// Gets a value indicating whether a module, reference or property was edited since the project was created
    /// or loaded (spec 33 section 6.3).
    /// </summary>
    internal bool IsEdited { get; private set; }

    /// <summary>Records that the project changed, so that it is written source-only.</summary>
    internal void MarkEdited()
    {
        IsEdited = true;
    }

    /// <summary>Clears the edited flag; the reader calls it when a project has just been loaded.</summary>
    internal void ResetEdited()
    {
        IsEdited = false;
    }

    private void SetProperty(ref string? field, string? value)
    {
        if (!string.Equals(field, value, StringComparison.Ordinal))
        {
            field = value;
            MarkEdited();
        }
    }
}
