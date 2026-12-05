/**
 * Records what `describer`'s `aria-describedby` said each time `element` took focus: the texts of the
 * elements it named, as they were at that moment. A screen reader reads the description once, on focus, so
 * focus moved to a field before its error renders announces the field without the error (spec 0010, review
 * round 1, Low-2). `describer` is the element that carries `aria-describedby`, the field itself by default.
 */
export function descriptionsAtFocus(element: HTMLElement, describer: HTMLElement = element): string[] {
  const seen: string[] = [];
  element.addEventListener('focus', () => {
    const ids = (describer.getAttribute('aria-describedby') ?? '').split(' ').filter(Boolean);
    seen.push(ids.map((id) => element.ownerDocument.getElementById(id)?.textContent ?? '').join(' '));
  });
  return seen;
}
