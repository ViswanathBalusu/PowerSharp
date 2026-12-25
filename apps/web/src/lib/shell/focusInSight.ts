/**
 * Brings the control with the focus back into sight after something inside `area` has scrolled by itself. A person who works with the keyboard
 * would otherwise go on with a control that nobody sees (WCAG 2.2, 2.4.11). It moves nothing when the focus is elsewhere or in sight.
 */
export function keepFocusInSight(area: Element | null | undefined): void {
  const focused = document.activeElement;
  if (focused !== null && area !== null && area !== undefined && focused !== area && area.contains(focused)) focused.scrollIntoView({ block: 'nearest' });
}
