import { flatNav } from "./nav";

/** One page of out/search.json, written by scripts/search-index.mjs after the build. */
export type IndexedPage = {
  url: string;
  title: string;
  /** [anchor, heading, text]; the first section has neither anchor nor heading. */
  sections: Array<[string, string, string]>;
};

export type Hit = { href: string; page: string; heading: string; snippet: string };

const MAX_HITS = 12;
const SNIPPET = 140;

/** What the box searches when there is no index: `next dev`, or a request that failed. */
export function titlesOnly(): IndexedPage[] {
  return flatNav().map((l) => ({ url: `${l.href}/`, title: l.title, sections: [["", "", l.group]] }));
}

function snippetOf(text: string, term: string): string {
  const at = text.toLowerCase().indexOf(term);
  const from = at < 50 ? 0 : text.lastIndexOf(" ", at - 30) + 1;
  const cut = text.slice(from, from + SNIPPET);
  return (from > 0 ? "… " : "") + cut + (from + SNIPPET < text.length ? " …" : "");
}

/**
 * Every word must be found in the section, its heading or its page's title. A word in a title is
 * worth more than one in a heading, and that more than one in the text.
 */
export function search(pages: IndexedPage[], query: string): Hit[] {
  const terms = query.toLowerCase().split(/\s+/).filter(Boolean);
  if (terms.length === 0) return [];

  const scored: Array<Hit & { score: number }> = [];

  for (const page of pages) {
    const title = page.title.toLowerCase();

    for (const [anchor, heading, text] of page.sections) {
      const head = heading.toLowerCase();
      const body = text.toLowerCase();
      let score = 0;

      for (const term of terms) {
        // The title counts once per page, on its opening section, or every section of a page whose
        // title matches would crowd out the other pages.
        const inTitle = !anchor && title.includes(term);
        const found =
          (inTitle ? 12 : 0) + (head.includes(term) ? 6 : 0) + (body.includes(term) ? 1 : 0);

        if (found === 0 && !title.includes(term)) {
          score = 0;
          break;
        }

        score += found;
        if (!anchor && title.startsWith(term)) score += title === term ? 10 : 4;
        if (head === term) score += 6;
      }

      if (score > 0) {
        const inText = terms.find((t) => body.includes(t));
        scored.push({
          href: anchor ? `${page.url}#${anchor}` : page.url,
          page: page.title,
          heading,
          snippet: snippetOf(text, inText ?? ""),
          score,
        });
      }
    }
  }

  return scored.sort((a, b) => b.score - a.score).slice(0, MAX_HITS);
}
