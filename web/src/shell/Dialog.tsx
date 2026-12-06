import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

interface DialogProps {
  /** Text, or text with an unbroken part (a business id); it names the dialog. */
  title: ReactNode;
  onClose: () => void;
  children: ReactNode;
  /** While true (e.g. saving), Escape does not close and the dialog is marked busy (spec 0020, VERIFY round 1, Info-2). */
  busy?: boolean;
}

/**
 * A modal dialog (spec 0005, Accessibility): the rest of the page is inert while it is open, Tab
 * stays inside, Escape closes, and focus returns to the control that opened it. The drawer of
 * spec 0003 uses the same inert approach.
 */
export function Dialog({ title, onClose, children, busy = false }: DialogProps) {
  const titleId = useId();
  const panel = useRef<HTMLDivElement>(null);
  const [host] = useState(() => document.createElement('div'));
  const close = useRef(onClose);
  const isBusy = useRef(busy);
  useEffect(() => {
    close.current = onClose;
    isBusy.current = busy;
  });

  useEffect(() => {
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    document.body.appendChild(host);
    const madeInert = Array.from(document.body.children).filter(
      (element): element is HTMLElement => element !== host && element instanceof HTMLElement && !element.inert,
    );
    madeInert.forEach((element) => (element.inert = true));
    (panel.current?.querySelector<HTMLElement>('[data-autofocus]') ?? panel.current?.querySelector<HTMLElement>(FOCUSABLE) ?? panel.current)?.focus();

    function onKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        if (!isBusy.current) {
          event.preventDefault();
          close.current();
        }
        return;
      }
      if (event.key !== 'Tab' || !panel.current) return;
      const focusable = Array.from(panel.current.querySelectorAll<HTMLElement>(FOCUSABLE));
      if (focusable.length === 0) {
        event.preventDefault();
        return;
      }
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      const inside = panel.current.contains(document.activeElement);
      if (event.shiftKey && (document.activeElement === first || !inside)) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && (document.activeElement === last || !inside)) {
        event.preventDefault();
        first.focus();
      }
    }

    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('keydown', onKeyDown);
      madeInert.forEach((element) => (element.inert = false));
      host.remove();
      opener?.focus();
    };
  }, [host]);

  return createPortal(
    <div className="dialog-backdrop">
      <div ref={panel} role="dialog" aria-modal="true" aria-labelledby={titleId} aria-busy={busy || undefined} tabIndex={-1} className="dialog card">
        <h2 id={titleId} className="dialog-title">
          {title}
        </h2>
        <div className="dialog-body">{children}</div>
      </div>
    </div>,
    host,
  );
}
