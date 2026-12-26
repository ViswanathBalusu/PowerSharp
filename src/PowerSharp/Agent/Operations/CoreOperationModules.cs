// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The operation modules of the core package (spec 38 section 6.1, FR-AIX-030, FR-AIX-130): the one explicit list that
/// <see cref="OperationRegistry.Core"/>, <see cref="OperationRegistryBuilder.AddCore"/>, <c>Presentation.Apply</c> and the schema export
/// read, and so the one place where a built-in operation becomes reachable.
/// </summary>
/// <remarks>
/// <para>
/// <b>To register the operations of an area</b> (deck, slides, text, shapes, pictures, tables, charts, SmartArt, media and others), write
/// an <see cref="IOperationModule"/> in the area's folder under <c>Agent/Operations</c> with a static <c>Instance</c>, list its
/// <see cref="OperationDescriptor"/>s in a fixed order, and add the instance to <see cref="All"/>: one line, as in
/// <c>[Charts.ChartOperationModule.Instance, Animations.AnimationOperationModule.Instance]</c>. Nothing is discovered by reflection (NFR-AIX-003). The registry refuses two operations
/// with the same name, so a duplicate fails at the first use of <see cref="OperationRegistry.Core"/>; a test of the core assembly fails
/// when a <see cref="DeckOperation"/> type of it is in no module here (<c>CoreOperationModulesTests</c>).
/// </para>
/// <para>
/// Modules of other assemblies (importers, area packages, spec 31 FR-IMP-470) are not listed here; a host adds them with
/// <see cref="OperationRegistryBuilder.Add(IOperationModule)"/>.
/// </para>
/// </remarks>
internal static class CoreOperationModules
{
    /// <summary>Gets the modules, in a fixed order; each name is unique and each operation name is unique across the modules.</summary>
    internal static IOperationModule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [Shapes.ShapeOperationModule.Instance, Package.PackageOperationModule.Instance, Brand.BrandOperationModule.Instance, Media.MediaOperationModule.Instance, Pictures.PictureOperationModule.Instance, Objects.ObjectOperationModule.Instance, Tables.TableOperationModule.Instance, SmartArt.SmartArtOperationModule.Instance, Text.TextOperationModule.Instance, Formatting.FormattingOperationModule.Instance, Slides.DocumentOperationModule.Instance, Charts.ChartOperationModule.Instance, Animations.AnimationOperationModule.Instance, DocumentPartOperationModule.Instance, Themes.ThemeOperationModule.Instance, Fonts.FontOperationModule.Instance, Localization.LocalizationOperationModule.Instance, Compression.CompressionOperationModule.Instance, OperationLogOperationModule.Instance, Accessibility.AccessibilityOperationModule.Instance, BindingOperationModule.Instance, Workbooks.WorkbookImportOperationModule.Instance, Importing.ImportOperationModule.Instance, Security.SecurityOperationModule.Instance, Vba.VbaOperationModule.Instance, Rendering.RenderingOperationModule.Instance, Equations.MathOperationModule.Instance]);
}
