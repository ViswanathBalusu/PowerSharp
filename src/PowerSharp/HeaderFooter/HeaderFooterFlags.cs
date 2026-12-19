// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// Which header and footer items a master, a layout, the notes master or the handout master offers its pages (<c>p:hf</c>,
/// spec 07 sections 3.4 and 6.2, FR-DOM-120, SR-DOM-026).
/// </summary>
/// <remarks>
/// <para>
/// A page that has no <c>p:hf</c> element holds <see langword="null"/> in its <c>HeaderFooter</c> property; that is a different state
/// from <c>new HeaderFooterFlags()</c>, an element with no attribute, which enables every item because each attribute defaults to
/// <see langword="true"/> (<c>CT_HeaderFooter</c>). The two never compare equal and are written differently.
/// </para>
/// <para>
/// The value is immutable: change the flags by assigning a new value, for example <c>layout.HeaderFooter = flags with { Footer = false }</c>,
/// so that the assignment is one mutation that a transaction can take back.
/// </para>
/// </remarks>
/// <param name="SlideNumber">Whether the slide-number item is offered (<c>p:hf@sldNum</c>).</param>
/// <param name="Header">Whether the header item is offered (<c>p:hf@hdr</c>); only notes pages and handout pages use it (FR-DOM-126).</param>
/// <param name="Footer">Whether the footer item is offered (<c>p:hf@ftr</c>).</param>
/// <param name="DateTime">Whether the date-and-time item is offered (<c>p:hf@dt</c>).</param>
public sealed record HeaderFooterFlags(bool SlideNumber = true, bool Header = true, bool Footer = true, bool DateTime = true);
