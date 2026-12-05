import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterAll, afterEach, beforeAll, beforeEach } from 'vitest';
import { refuseFocusInsideInert } from './inert';
import { server } from './server';

// Every test: focus() refuses an inert subtree as a browser does, so focus moved while a modal keeps the
// page inert is lost in a test as it is live (spec 0009, VERIFY round 1, M-1; review round 3, Low-1).
let restoreFocus: () => void;
beforeAll(() => server.listen({ onUnhandledFrame: 'error' }));
beforeEach(() => {
  restoreFocus = refuseFocusInsideInert();
});
afterEach(() => {
  cleanup();
  restoreFocus();
  server.resetHandlers();
  window.localStorage.clear();
  window.sessionStorage.clear();
});
afterAll(() => server.close());
