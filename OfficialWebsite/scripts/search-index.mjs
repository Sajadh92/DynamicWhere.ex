// Writes out/search.json, the index behind the search box: every docs page, cut at its headings.
//
// It reads the exported HTML rather than the page sources, so what a reader can see is what they can
// find, and a new page is searchable without being registered anywhere but lib/nav.ts.
// Runs after `next build`. `next dev` has no index; there the box falls back to page titles.

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const out = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..", "out");
const ENTITIES = { amp: "&", lt: "<", gt: ">", quot: '"', nbsp: " " };

export function toText(html) {
  return html
    .replace(/<(script|style|svg|button)\b[\s\S]*?<\/\1>/g, " ")
    // React separates adjacent text nodes with an empty comment, inside a word as well as between two.
    .replace(/<!--[\s\S]*?-->/g, "")
    // Inline tags hold part of a word (`<code>Filter</code>s`), every other tag ends one.
    .replace(/<\/?(a|b|code|em|i|span|strong)\b[^>]*>/g, "")
    .replace(/<[^>]+>/g, " ")
    .replace(/&#x([0-9a-f]+);/gi, (_, hex) => String.fromCodePoint(parseInt(hex, 16)))
    .replace(/&#(\d+);/g, (_, dec) => String.fromCodePoint(Number(dec)))
    .replace(/&(\w+);/g, (whole, name) => ENTITIES[name] ?? whole)
    .replace(/\s+/g, " ")
    .trim();
}

/** [[anchor, heading, text], ...]; the first has no anchor and holds what stands above the first h2. */
export function sectionsOf(article) {
  const parts = article.split(/<h[23]\b([^>]*)>([\s\S]*?)<\/h[23]>/);
  const sections = [["", "", toText(parts[0].replace(/<h1\b[\s\S]*?<\/h1>/, ""))]];

  for (let i = 1; i < parts.length; i += 3) {
    const id = parts[i].match(/\bid="([^"]+)"/)?.[1] ?? "";
    sections.push([id, toText(parts[i + 1]), toText(parts[i + 2])]);
  }

  return sections;
}

function pagesUnder(dir) {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) return pagesUnder(full);
    return entry.name === "index.html" ? [full] : [];
  });
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const pages = pagesUnder(path.join(out, "docs")).sort().map((file) => {
    const html = fs.readFileSync(file, "utf8");
    const article = html.match(/<article\b[^>]*>([\s\S]*?)<\/article>/)?.[1];
    const title = article && toText(article.match(/<h1\b[^>]*>([\s\S]*?)<\/h1>/)?.[1] ?? "");

    if (!title) {
      console.error(`search-index: no article with an h1 in ${path.relative(out, file)}`);
      process.exit(1);
    }

    // Previous and Next name other pages, which would match on every neighbour of the right one.
    const body = article.replace(/<nav\b[^>]*data-page-nav[\s\S]*?<\/nav>/, "");
    const url = `/${path.relative(out, path.dirname(file)).split(path.sep).join("/")}/`;

    // The full llms.txt stands on this page. Indexed, it would answer every search with one page.
    const sections = sectionsOf(body).map(([id, heading, text]) =>
      url === "/docs/ai/" ? [id, heading, text.slice(0, 1500)] : [id, heading, text]);

    return { url, title, sections };
  });

  const json = JSON.stringify(pages);
  fs.writeFileSync(path.join(out, "search.json"), json);
  console.log(`search-index: ${pages.length} pages, ${pages.reduce((n, p) => n + p.sections.length, 0)} sections, ${Math.round(json.length / 1024)} KB`);
}
