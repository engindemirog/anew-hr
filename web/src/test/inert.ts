/** True when the element or one of its ancestors is inert (the `inert` attribute or property). */
export function isInsideInert(element: Element): boolean {
  for (let node: Element | null = element; node; node = node.parentElement) {
    if (node.hasAttribute('inert') || (node as HTMLElement).inert === true) return true;
  }
  return false;
}

/**
 * jsdom does not implement `inert`: it lets focus land inside an inert subtree, where a browser silently
 * drops it. Installed for a test, `focus()` behaves as in a browser, so a focus moved while a modal still
 * keeps the page inert is lost in the test as it is live (spec 0009, VERIFY round 1, M-1).
 * Returns the function that restores jsdom's own `focus()`.
 */
export function refuseFocusInsideInert(): () => void {
  const original = HTMLElement.prototype.focus;
  HTMLElement.prototype.focus = function focus(this: HTMLElement, options?: FocusOptions) {
    if (isInsideInert(this)) return;
    original.call(this, options);
  };
  return () => {
    HTMLElement.prototype.focus = original;
  };
}
