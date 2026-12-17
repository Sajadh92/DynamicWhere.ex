#!/usr/bin/env node
// Builds the dynamicwhere agent skill from OfficialWebsite/public/llms.txt.
//
// llms.txt is the hand-written source of truth. This script never edits it: it cuts the file into
// one reference per section (three sections in two or three parts), byte for byte, and fills
// SKILL.template.md with the version, the install block and a table routing each task to a file.
// sections.json names every section and part; a section it does not name fails the build, so a new
// section in llms.txt cannot ship without a file and a sentence saying when to read it.
//
// The hard rules in SKILL.template.md restate the llms.txt preamble (everything before "## 1."), which
// is not copied into any reference. sections.json keeps a sha256 of that preamble in preambleSha256, so
// an edit there fails the build until someone has re-read the hard rules. The version number is masked
// before hashing: every occurrence of the version from line 7 (line 7 itself and the install block)
// becomes {{VERSION}}, so a release bump alone does not fail, and any other edit to the preamble does.
//
//   node build/skill/generate.mjs           write plugins/dynamicwhere/skills/dynamicwhere/
//   node build/skill/generate.mjs --check   compare with what is on disk; exit 1 on any difference
//
// The skill folder holds only generated files. --check counts any other file or folder in it, at any
// depth and of any type, as drift; a write removes them.
//
// Zero dependencies, Node 18 or later.

import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));

export const repoRoot = path.resolve(here, "..", "..");
export const skillName = "dynamicwhere";
export const skillDir = path.join(repoRoot, "plugins", "dynamicwhere", "skills", skillName);
export const llmsPath = path.join(repoRoot, "OfficialWebsite", "public", "llms.txt");

export const templatePath = path.join(here, "SKILL.template.md");
export const sectionsPath = path.join(here, "sections.json");

const maxSkillLines = 150;
const maxDescription = 1024;
const LF = 0x0a;
const CR = 0x0d;

/** Splits a buffer into lines, each keeping its own bytes and its LF. */
function splitLines(buffer) {
  const lines = [];
  let start = 0;

  while (start < buffer.length) {
    const end = buffer.indexOf(LF, start);
    const stop = end === -1 ? buffer.length : end + 1;
    const bytes = buffer.subarray(start, stop);
    const text = bytes.toString("utf8").replace(/\n$/, "");

    lines.push({ start, stop, bytes, text });
    start = stop;
  }

  return lines;
}

function generatedHeader(number, part, count, firstFile) {
  const where = count === 1
    ? `section ${number}`
    : `section ${number} (part ${part} of ${count}, start with ${firstFile})`;

  return `<!-- Generated from llms.txt ${where} by build/skill/generate.mjs. Do not edit. -->\n\n`;
}

function escapeCell(text) {
  return text.replace(/\|/g, "\\|");
}

/** sha256 of the preamble bytes with the version masked; see the comment at the top. */
export function preambleHash(preamble, version) {
  const text = preamble.toString("utf8");
  const masked = version ? text.split(version).join("{{VERSION}}") : text;

  return crypto.createHash("sha256").update(masked, "utf8").digest("hex");
}

/**
 * Builds the whole skill in memory.
 * @param {{ llms?: string, template?: string, sections?: string }} [sources] input paths; the repo's by default
 * @returns {Map<string, Buffer>} paths relative to the skill folder, forward slashes, to their bytes
 */
export function buildSkill(sources = {}) {
  const errors = [];
  const llms = fs.readFileSync(sources.llms ?? llmsPath);
  const template = fs.readFileSync(sources.template ?? templatePath);
  const sectionsRaw = fs.readFileSync(sources.sections ?? sectionsPath);

  for (const [name, bytes] of [["llms.txt", llms], ["SKILL.template.md", template], ["sections.json", sectionsRaw]]) {
    if (bytes.includes(CR)) {
      errors.push(`${name} contains a CR byte; it must use LF line endings`);
    }
  }

  const config = JSON.parse(sectionsRaw.toString("utf8"));
  const map = Array.isArray(config.sections) ? config.sections : [];

  if (!Array.isArray(config.sections)) {
    errors.push("sections.json has no 'sections' array");
  }

  if (!/^[0-9a-f]{64}$/.test(config.preambleSha256 ?? "")) {
    errors.push("sections.json has no preambleSha256 (64 lowercase hex characters)");
  }
  const lines = splitLines(llms);

  // Sections start at "## N. Title" outside a code fence.
  const sections = [];
  let fenced = false;

  lines.forEach((line, index) => {
    if (line.text.startsWith("```")) {
      fenced = !fenced;
      return;
    }

    const match = !fenced && /^## (\d+)\. (.+)$/.exec(line.text);

    if (match) {
      sections.push({ number: Number(match[1]), title: match[2], first: index });
    }
  });

  if (fenced) {
    errors.push("llms.txt ends inside a code fence");
  }

  if (sections.length === 0) {
    throw new Error("llms.txt has no '## N. Title' section outside a code fence");
  }

  sections.forEach((section, index) => {
    section.last = index + 1 < sections.length ? sections[index + 1].first : lines.length;

    if (section.number !== index + 1) {
      errors.push(`llms.txt section '${section.title}' is numbered ${section.number}, expected ${index + 1}`);
    }
  });

  // Map entries against sections, both ways.
  const byTitle = new Map();

  for (const entry of map) {
    if (byTitle.has(entry.title)) {
      errors.push(`sections.json names '${entry.title}' twice`);
    }

    byTitle.set(entry.title, entry);
  }

  const titles = new Set(sections.map((section) => section.title));

  for (const section of sections) {
    if (!byTitle.has(section.title)) {
      errors.push(`llms.txt section ${section.number} '${section.title}' has no entry in sections.json`);
    }
  }

  for (const entry of map) {
    if (!titles.has(entry.title)) {
      errors.push(`sections.json entry '${entry.title}' matches no llms.txt section title`);
    }
  }

  // Cut each section into its parts.
  const files = new Map();
  const references = [];
  const seenFiles = new Set();

  for (const section of sections) {
    const entry = byTitle.get(section.title);

    if (!entry) {
      continue;
    }

    if (!Array.isArray(entry.parts) || entry.parts.length === 0) {
      errors.push(`sections.json entry '${entry.title}' has no parts`);
      continue;
    }

    // Subheadings of this section, outside fences, by exact text.
    const headings = new Map();
    let inFence = false;

    for (let index = section.first + 1; index < section.last; index++) {
      const text = lines[index].text;

      if (text.startsWith("```")) {
        inFence = !inFence;
      } else if (!inFence && text.startsWith("#")) {
        headings.set(text, [...(headings.get(text) ?? []), index]);
      }
    }

    const starts = [];

    entry.parts.forEach((part, k) => {
      if (!/^[a-z0-9-]+\.md$/.test(part.file ?? "")) {
        errors.push(`'${entry.title}' part ${k + 1}: file name '${part.file}' must match [a-z0-9-]+.md`);
      }

      if (seenFiles.has(part.file)) {
        errors.push(`file '${part.file}' is used by more than one part`);
      }

      seenFiles.add(part.file);

      if (typeof part.readWhen !== "string" || part.readWhen.trim() === "") {
        errors.push(`'${part.file}' has no readWhen sentence`);
      }

      if (k === 0) {
        if (part.startAt !== undefined) {
          errors.push(`'${part.file}' is the first part of '${entry.title}' and must not have startAt`);
        }

        starts.push(section.first);
        return;
      }

      const found = headings.get(part.startAt) ?? [];

      if (found.length === 0) {
        errors.push(`'${part.file}': startAt '${part.startAt}' is not a heading in section ${section.number}`);
      } else if (found.length > 1) {
        errors.push(`'${part.file}': startAt '${part.startAt}' appears ${found.length} times in section ${section.number}`);
      } else if (found[0] <= starts[starts.length - 1]) {
        errors.push(`'${part.file}': startAt '${part.startAt}' comes before the part listed ahead of it`);
      }

      starts.push(found[0] ?? section.first);
    });

    entry.parts.forEach((part, k) => {
      const from = lines[starts[k]].start;
      const to = k + 1 < starts.length ? lines[starts[k + 1]].start : (lines[section.last]?.start ?? llms.length);
      const header = generatedHeader(section.number, k + 1, entry.parts.length, entry.parts[0].file);

      files.set(`references/${part.file}`, Buffer.concat([Buffer.from(header, "utf8"), llms.subarray(from, to)]));
      references.push({ section, part, k, count: entry.parts.length });
    });
  }

  // {{VERSION}} from line 7, {{INSTALL}} from the preamble's install block.
  const versionMatch = /Version (\d+\.\d+\.\d+[\w.-]*) · targets/.exec(lines[6]?.text ?? "");

  if (!versionMatch) {
    errors.push("llms.txt line 7 does not read 'Version X.Y.Z · targets ...'");
  }

  let install = null;
  let blockStart = -1;

  for (let index = 0; index < sections[0].first; index++) {
    if (!lines[index].text.startsWith("```")) {
      continue;
    }

    if (blockStart === -1) {
      blockStart = index;
      continue;
    }

    const block = lines.slice(blockStart, index + 1);

    if (install === null && block.some((line) => line.text.startsWith("dotnet add package DynamicWhere.ex --version "))) {
      install = block.map((line) => line.text).join("\n");
    }

    blockStart = -1;
  }

  if (install === null) {
    errors.push("llms.txt preamble has no fenced block with 'dotnet add package DynamicWhere.ex --version'");
  }

  const preamble = preambleHash(llms.subarray(0, lines[sections[0].first].start), versionMatch?.[1]);

  if (/^[0-9a-f]{64}$/.test(config.preambleSha256 ?? "") && preamble !== config.preambleSha256) {
    errors.push(`llms.txt preamble changed: review SKILL.template.md hard rules, then update preambleSha256 in build/skill/sections.json to ${preamble}`);
  }

  const rows = ["| # | Section | File | Read when |", "| --- | --- | --- | --- |"];

  for (const { section, part, k, count } of references) {
    const title = count === 1 ? section.title : `${section.title} (part ${k + 1} of ${count})`;

    rows.push(`| ${section.number} | ${escapeCell(title)} | [${part.file}](references/${part.file}) | ${escapeCell(part.readWhen ?? "")} |`);
  }

  let skill = template.toString("utf8");

  for (const [marker, value] of [["{{VERSION}}", versionMatch?.[1] ?? ""], ["{{INSTALL}}", install ?? ""], ["{{ROUTER}}", rows.join("\n")]]) {
    const count = skill.split(marker).length - 1;

    if (count !== 1) {
      errors.push(`SKILL.template.md has ${count} ${marker} markers, expected 1`);
    }

    skill = skill.split(marker).join(value);
  }

  if (/\{\{[A-Z]+\}\}/.test(skill)) {
    errors.push("SKILL.template.md has an unknown {{MARKER}}");
  }

  // The template may only name reference files that exist.
  for (const match of skill.matchAll(/references\/([a-z0-9-]+\.md)|`([a-z0-9-]+\.md)`/g)) {
    const file = match[1] ?? match[2];

    if (!files.has(`references/${file}`)) {
      errors.push(`SKILL.template.md names references/${file}, which is not generated`);
    }
  }

  const frontmatter = /^---\n([\s\S]*?)\n---\n/.exec(skill);

  if (!frontmatter) {
    errors.push("SKILL.md has no frontmatter");
  } else {
    const keys = frontmatter[1].split("\n").map((line) => /^([A-Za-z_-]+):/.exec(line)?.[1]).filter(Boolean);
    const name = /^name: (.*)$/m.exec(frontmatter[1])?.[1];
    const description = /^description: (.*)$/m.exec(frontmatter[1])?.[1] ?? "";

    if (keys.join(",") !== "name,description") {
      errors.push(`SKILL.md frontmatter keys are '${keys.join(",")}'; only name and description are allowed`);
    }

    if (name !== skillName) {
      errors.push(`SKILL.md name is '${name}', expected '${skillName}'`);
    }

    if (description.length === 0 || description.length > maxDescription) {
      errors.push(`SKILL.md description is ${description.length} characters; it must be 1 to ${maxDescription}`);
    }
  }

  const skillLines = skill.endsWith("\n") ? skill.split("\n").length - 1 : skill.split("\n").length;

  if (skillLines > maxSkillLines) {
    errors.push(`SKILL.md is ${skillLines} lines; the limit is ${maxSkillLines}`);
  }

  files.set("SKILL.md", Buffer.from(skill, "utf8"));

  for (const [file, bytes] of files) {
    if (bytes.includes(CR)) {
      errors.push(`${file} would contain a CR byte`);
    }
  }

  if (errors.length > 0) {
    throw new Error(`The agent skill cannot be generated:\n  ${errors.join("\n  ")}`);
  }

  return new Map([...files].sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0)));
}

/**
 * Everything on disk under the skill folder that the build does not produce: any file not in `files`
 * and any folder no generated file lives in, at any depth. Symbolic links are listed, never followed.
 * A stray folder is listed once, without its contents. Paths are relative, forward slashes.
 */
export function strayEntries(files, dir = skillDir) {
  const folders = new Set();

  for (const file of files.keys()) {
    const parts = file.split("/");

    for (let index = 1; index < parts.length; index++) {
      folders.add(parts.slice(0, index).join("/"));
    }
  }

  const stray = [];

  function walk(relative) {
    for (const entry of fs.readdirSync(path.join(dir, relative), { withFileTypes: true })) {
      const name = relative ? `${relative}/${entry.name}` : entry.name;

      if (entry.isDirectory()) {
        if (folders.has(name)) {
          walk(name);
        } else {
          stray.push(`${name}/`);
        }
      } else if (!entry.isFile() || !files.has(name)) {
        stray.push(name);
      }
    }
  }

  if (fs.existsSync(dir)) {
    walk("");
  }

  return stray.sort();
}

export function write(files, dir = skillDir) {
  const root = path.resolve(dir);

  fs.mkdirSync(root, { recursive: true });

  for (const stale of strayEntries(files, root)) {
    const target = path.resolve(root, stale);

    if (!target.startsWith(root + path.sep)) {
      throw new Error(`refusing to remove ${target}: it is outside ${root}`);
    }

    fs.rmSync(target, { recursive: true, force: true });
    console.log(`  removed  ${stale}`);
  }

  for (const [file, bytes] of files) {
    fs.mkdirSync(path.dirname(path.join(root, file)), { recursive: true });
    fs.writeFileSync(path.join(root, file), bytes);
  }

  console.log(`Wrote ${files.size} files to ${path.relative(repoRoot, root)}`);
}

export function check(files, dir = skillDir) {
  const problems = [];

  for (const [file, bytes] of files) {
    const target = path.join(dir, file);

    if (!fs.existsSync(target) || !fs.lstatSync(target).isFile()) {
      problems.push(`missing  ${file}`);
    } else if (!fs.readFileSync(target).equals(bytes)) {
      problems.push(`differs  ${file}`);
    }
  }

  for (const stale of strayEntries(files, dir)) {
    problems.push(`stray    ${stale}`);
  }

  if (problems.length > 0) {
    console.error(`The agent skill is out of date with llms.txt (${problems.length} files):`);

    for (const problem of problems) {
      console.error(`  ${problem}`);
    }

    console.error("Run: node build/skill/generate.mjs");
    return false;
  }

  console.log(`The agent skill matches llms.txt (${files.size} files).`);
  return true;
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  try {
    const files = buildSkill();

    if (process.argv.includes("--check")) {
      process.exitCode = check(files) ? 0 : 1;
    } else {
      write(files);
    }
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
