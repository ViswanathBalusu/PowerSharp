import { expect, type Download, type Page } from '@playwright/test';

/** Clicks on a link in the page that offers a file under a name, and gives the name that the browser suggests to the person. */
async function nameOf(page: Page, name: string): Promise<string> {
  const [file] = await Promise.all([
    page.waitForEvent('download'),
    page.evaluate((given) => {
      const link = document.createElement('a');
      link.href = URL.createObjectURL(new Blob(['x'], { type: 'application/octet-stream' }));
      link.download = given;
      document.body.append(link);
      link.click();
    }, name),
  ]);
  return file.suggestedFilename();
}

/**
 * Does what starts a download, and checks the name of the file. The app has to give the browser exactly this name. What the browser makes of it is its own matter: WebKit on Linux writes
 * "A_name.pptx" for "A name.pptx". So the name that the person gets is compared with the one that the same browser suggests on an empty page, which has neither the app nor its server.
 */
export async function download(page: Page, name: string, start: () => Promise<unknown>): Promise<Download> {
  await page.evaluate(() => {
    const given: string[] = [];
    (window as unknown as { downloadNames: string[] }).downloadNames = given;
    const note = (event: Event) => {
      if (event.target instanceof HTMLAnchorElement && event.target.hasAttribute('download')) given.push(event.target.download);
    };
    document.addEventListener('click', note, { capture: true });
  });
  const [file] = await Promise.all([page.waitForEvent('download'), start()]);
  expect(await page.evaluate(() => (window as unknown as { downloadNames: string[] }).downloadNames), 'the name that the app gives the browser').toEqual([name]);

  const empty = await page.context().newPage();
  const expected = await nameOf(empty, name);
  await empty.close();
  expect(file.suggestedFilename(), 'the name that this browser makes of it on any page').toBe(expected);
  return file;
}
