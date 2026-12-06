/**
 * Spec 0015: jsdom's FormData and File are not the ones Node's fetch knows, so a form sent from a test fails before any
 * handler sees it. Installed outside the mock server's own fetch, this writes such a form as the browser would — a
 * multipart body with its boundary — and sends that; every other request goes through unchanged.
 */
export function sendFormsAsMultipart(): () => void {
  const fetchBefore = globalThis.fetch;
  const encoder = new TextEncoder();

  const bytesOf = (blob: Blob): Promise<Uint8Array> =>
    new Promise<Uint8Array>((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(new Uint8Array(reader.result as ArrayBuffer));
      reader.onerror = () => reject(reader.error ?? new Error('unreadable'));
      reader.readAsArrayBuffer(blob);
    });

  async function multipart(form: FormData, boundary: string): Promise<Uint8Array<ArrayBuffer>> {
    const parts: Uint8Array[] = [];
    for (const [name, value] of form.entries()) {
      if (typeof value === 'string') {
        parts.push(encoder.encode(`--${boundary}\r\nContent-Disposition: form-data; name="${name}"\r\n\r\n${value}\r\n`));
      } else {
        const type = value.type || 'application/octet-stream';
        parts.push(encoder.encode(`--${boundary}\r\nContent-Disposition: form-data; name="${name}"; filename="${value.name}"\r\nContent-Type: ${type}\r\n\r\n`));
        parts.push(await bytesOf(value));
        parts.push(encoder.encode('\r\n'));
      }
    }
    parts.push(encoder.encode(`--${boundary}--\r\n`));
    const body = new Uint8Array(parts.reduce((length, part) => length + part.length, 0));
    let offset = 0;
    for (const part of parts) {
      body.set(part, offset);
      offset += part.length;
    }
    return body;
  }

  globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
    if (!(init?.body instanceof FormData)) return fetchBefore(input, init);
    const boundary = 'anewhr-test-boundary';
    const headers = new Headers(init.headers);
    headers.set('Content-Type', `multipart/form-data; boundary=${boundary}`);
    return fetchBefore(input, { ...init, headers, body: await multipart(init.body, boundary) });
  };
  return () => {
    globalThis.fetch = fetchBefore;
  };
}
