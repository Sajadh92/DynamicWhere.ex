// Pages built before 2026-12-29 load their stylesheet as a file, and a browser can bring such a page
// back from its own cache. This keeps the last two names working, with today's stylesheet in them.
// Pages carry their styling inside since then, so this script can go after a few months.
import { copyFileSync, readdirSync } from "node:fs";

const dir = new URL("../out/_next/static/css/", import.meta.url);
const current = readdirSync(dir).filter((f) => f.endsWith(".css"));
if (current.length !== 1) throw new Error(`old-stylesheets: expected one stylesheet, found ${current.length}`);

for (const old of ["883d8bba6f93415e.css", "0ea4a5a893000f78.css"]) {
  if (old !== current[0]) copyFileSync(new URL(current[0], dir), new URL(old, dir));
}
