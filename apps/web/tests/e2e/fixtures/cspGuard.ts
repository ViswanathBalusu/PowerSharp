import { expect, type BrowserContext } from '@playwright/test';

/** Collects what no page of the app may do: break the content security policy, throw, or ask another origin for something. */
export async function watch(context: BrowserContext, origins: string[]): Promise<() => void> {
  const found: string[] = [];
  await context.exposeBinding('reportPolicyViolation', (_, text: string) => void found.push(text));
  await context.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', (event) => {
      const report = (window as unknown as { reportPolicyViolation(text: string): void }).reportPolicyViolation;
      report(`${event.violatedDirective} blocked ${event.blockedURI} at ${event.sourceFile}:${event.lineNumber}`);
    });
  });
  context.on('console', (message) => {
    if (/content.security.policy|refused to/i.test(message.text())) found.push(message.text());
  });
  context.on('weberror', (error) => found.push(String(error.error().stack ?? error.error())));
  context.on('request', (request) => {
    const url = new URL(request.url());
    if (/^(https?|wss?):$/.test(url.protocol) && !origins.includes(url.origin)) found.push(`A request went to ${url.origin}.`);
    if (/token|access_/i.test(url.search)) found.push('A token is in an address.');
  });
  return () => expect(found, 'violations of the content security policy, errors and foreign requests').toEqual([]);
}
