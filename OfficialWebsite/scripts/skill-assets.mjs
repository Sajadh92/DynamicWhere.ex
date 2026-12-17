// Copies the agent skill into public/ so the site serves it, and zips it for claude.ai.
//
// The skill is generated from public/llms.txt into ../plugins/dynamicwhere/skills/dynamicwhere/ by
// build/skill/generate.mjs and committed there. This script only publishes that folder:
//
//   /skill/dynamicwhere/SKILL.md, /skill/dynamicwhere/references/*.md   the files, readable by URL
//   /skill/dynamicwhere-skill.zip                                      the folder at the zip root
//
// Runs before `next dev` and `next build`. public/skill/ is ignored by git.

import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { zipDirectory } from "../../build/skill/zip.mjs";

const site = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const source = path.resolve(site, "..", "plugins", "dynamicwhere", "skills", "dynamicwhere");
const target = path.join(site, "public", "skill");

if (!fs.existsSync(path.join(source, "SKILL.md")) || !fs.existsSync(path.join(source, "references"))) {
  console.error(`skill-assets: no skill at ${source}. Run: node build/skill/generate.mjs`);
  process.exit(1);
}

fs.rmSync(target, { recursive: true, force: true });
fs.mkdirSync(target, { recursive: true });
fs.cpSync(source, path.join(target, "dynamicwhere"), { recursive: true });

const zip = zipDirectory(source, "dynamicwhere");
fs.writeFileSync(path.join(target, "dynamicwhere-skill.zip"), zip);

const references = fs.readdirSync(path.join(source, "references")).filter((file) => file.endsWith(".md")).length;
console.log(`skill-assets: SKILL.md and ${references} references copied; dynamicwhere-skill.zip is ${zip.length} bytes`);
