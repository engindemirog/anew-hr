import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterAll, afterEach, beforeAll, beforeEach } from 'vitest';
import { sendFormsAsMultipart } from './formDataFetch';
import { refuseFocusInsideInert } from './inert';
import { server } from './server';

// Every test: focus() refuses an inert subtree as a browser does, so focus moved while a modal keeps the
// page inert is lost in a test as it is live (spec 0009, VERIFY round 1, M-1; review round 3, Low-1).
let restoreFocus: () => void;
let restoreFetch: () => void;
beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' });
  // After the mock server patched fetch, so a form is written out before the server's fetch reads it (spec 0015).
  restoreFetch = sendFormsAsMultipart();
});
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
afterAll(() => {
  restoreFetch();
  server.close();
});
