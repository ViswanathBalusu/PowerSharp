import type { Page } from '@playwright/test';

/** What sticks out of the page at the side, apart from what scrolls on its own. */
export const overflow = (page: Page) =>
  page.evaluate(() => {
    const width = document.documentElement.clientWidth;
    const scrolls = (element: Element): boolean => {
      for (let at = element.parentElement; at !== null; at = at.parentElement) if (getComputedStyle(at).overflowX !== 'visible') return true;
      return false;
    };
    const wide = [...document.querySelectorAll('body *')].filter((element) => {
      const box = element.getBoundingClientRect();
      return box.width > 1 && (box.right > width + 1 || box.left < -1) && !scrolls(element);
    });
    return { page: document.documentElement.scrollWidth - width, elements: wide.map((element) => `${element.tagName}.${element.className} ${element.textContent?.slice(0, 40)}`) };
  });
