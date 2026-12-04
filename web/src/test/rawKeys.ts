import en from '../i18n/locales/en.json';

type Tree = { [key: string]: string | Tree };
const keysOf = (tree: Tree, prefix = ''): string[] =>
  Object.entries(tree).flatMap(([key, value]) => (typeof value === 'string' ? [`${prefix}${key}`] : keysOf(value, `${prefix}${key}.`)));
const keys = new Set(keysOf(en as Tree));
const labels = ['aria-label', 'placeholder', 'title', 'alt'];

/**
 * Every product-text key shown as text in the container: one text node, or one label attribute, at a
 * time — never the joined text, where a key runs into its neighbours and cannot be told apart
 * (spec 0001 AC-5, spec 0006 AC-5; VERIFY round 1, F-3).
 */
export function rawKeysIn(container: HTMLElement): string[] {
  const found: string[] = [];
  const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT);
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const text = node.textContent?.trim() ?? '';
    if (keys.has(text)) found.push(text);
  }
  container.querySelectorAll(labels.map((name) => `[${name}]`).join(',')).forEach((element) => {
    for (const name of labels) {
      const value = element.getAttribute(name)?.trim();
      if (value && keys.has(value)) found.push(value);
    }
  });
  return found;
}
