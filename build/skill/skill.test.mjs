// Checks the generated agent skill against llms.txt, the plugin manifests and the zip writer.
//
//   node --test build/skill/skill.test.mjs

import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import test from "node:test";
import { inflateRawSync } from "node:zlib";
import {
  buildSkill, check, llmsPath, repoRoot, sectionsPath, skillDir, skillName, templatePath, write,
} from "./generate.mjs";
import { crc32, createZip } from "./zip.mjs";

const files = buildSkill();
const references = [...files.keys()].filter((file) => file.startsWith("references/"));
const skill = files.get("SKILL.md").toString("utf8");

/** Drops the generated comment line and the blank line after it. */
function body(bytes) {
  const first = bytes.indexOf(0x0a);
  assert.ok(bytes.subarray(0, first).toString("utf8").startsWith("<!-- Generated from llms.txt section "));
  assert.equal(bytes[first + 1], 0x0a, "the header line is followed by a blank line");

  return bytes.subarray(first + 2);
}

/** Section order: the number in each header, then the part. */
function order(file) {
  const header = files.get(file).subarray(0, 200).toString("utf8");
  const match = /section (\d+)(?: \(part (\d+) of)?/.exec(header);

  return Number(match[1]) * 100 + Number(match[2] ?? 1);
}

test("references put back together are llms.txt from section 1 to the end, byte for byte", () => {
  const llms = fs.readFileSync(llmsPath);
  const lines = llms.toString("utf8").split("\n");
  const firstSection = lines.findIndex((line) => line.startsWith("## 1. "));
  const offset = Buffer.byteLength(lines.slice(0, firstSection).map((line) => `${line}\n`).join(""), "utf8");

  assert.equal(firstSection, 69, "section 1 starts on line 70");

  const sorted = [...references].sort((a, b) => order(a) - order(b));
  const joined = Buffer.concat(sorted.map((file) => body(files.get(file))));

  assert.ok(joined.equals(llms.subarray(offset)), "the concatenated references differ from llms.txt");
});

test("every reference is linked from SKILL.md exactly once, and every link resolves", () => {
  for (const file of references) {
    const count = skill.split(`](${file})`).length - 1;
    assert.equal(count, 1, `${file} is linked ${count} times`);
  }

  for (const match of skill.matchAll(/\]\(([^)]+)\)/g)) {
    assert.ok(files.has(match[1]), `SKILL.md links ${match[1]}, which is not generated`);
  }
});

test("the skill name is valid and matches its folder", () => {
  const name = /^---\nname: (.+)\n/.exec(skill)?.[1];

  assert.match(name, /^[a-z0-9-]{1,64}$/);
  assert.equal(name, skillName);
  assert.equal(path.basename(skillDir), name);
});

test("no output carries a CR byte", () => {
  for (const [file, bytes] of files) {
    assert.ok(!bytes.includes(0x0d), `${file} contains a CR byte`);
  }
});

test("the generated files on disk are current", () => {
  for (const [file, bytes] of files) {
    assert.ok(fs.readFileSync(path.join(skillDir, file)).equals(bytes), `${file} is stale; run node build/skill/generate.mjs`);
  }
});

test("the plugin and marketplace manifests parse and agree on the name", () => {
  const plugin = JSON.parse(fs.readFileSync(path.join(repoRoot, "plugins", "dynamicwhere", ".claude-plugin", "plugin.json"), "utf8"));
  const marketplace = JSON.parse(fs.readFileSync(path.join(repoRoot, ".claude-plugin", "marketplace.json"), "utf8"));
  const entry = marketplace.plugins.find((candidate) => candidate.name === plugin.name);

  assert.equal(plugin.name, "dynamicwhere");
  assert.ok(entry, "the marketplace lists the plugin by its plugin.json name");
  assert.equal(path.resolve(repoRoot, entry.source), path.resolve(repoRoot, "plugins", "dynamicwhere"));
  assert.ok(fs.existsSync(path.join(repoRoot, entry.source, "skills", skillName, "SKILL.md")));
});

/** Reads a zip through its central directory and inflates every entry. */
function readZip(zip) {
  const end = zip.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]));
  assert.ok(end >= 0, "no end of central directory record");

  const count = zip.readUInt16LE(end + 10);
  const entries = new Map();
  let at = zip.readUInt32LE(end + 16);

  for (let index = 0; index < count; index++) {
    assert.equal(zip.readUInt32LE(at), 0x02014b50, "central directory signature");

    const flags = zip.readUInt16LE(at + 8);
    const method = zip.readUInt16LE(at + 10);
    const crc = zip.readUInt32LE(at + 16);
    const compressedSize = zip.readUInt32LE(at + 20);
    const size = zip.readUInt32LE(at + 24);
    const nameLength = zip.readUInt16LE(at + 28);
    const extraLength = zip.readUInt16LE(at + 30);
    const commentLength = zip.readUInt16LE(at + 32);
    const localOffset = zip.readUInt32LE(at + 42);
    const name = zip.subarray(at + 46, at + 46 + nameLength).toString("utf8");

    assert.equal(flags & 0x0800, 0x0800, `${name} has the UTF-8 flag`);
    assert.equal(method, 8, `${name} is deflated`);
    assert.equal(zip.readUInt32LE(localOffset), 0x04034b50, "local header signature");

    const dataStart = localOffset + 30 + zip.readUInt16LE(localOffset + 26) + zip.readUInt16LE(localOffset + 28);
    const data = inflateRawSync(zip.subarray(dataStart, dataStart + compressedSize));

    assert.equal(data.length, size, `${name} size`);
    assert.equal(crc32(data), crc, `${name} CRC`);

    entries.set(name, data);
    at += 46 + nameLength + extraLength + commentLength;
  }

  return entries;
}

test("the zip round-trips every file under dynamicwhere/", () => {
  const zip = createZip([...files].map(([file, data]) => ({ name: `${skillName}/${file}`, data })));
  const entries = readZip(zip);

  assert.deepEqual([...entries.keys()].sort(), [...files.keys()].map((file) => `${skillName}/${file}`).sort());

  for (const [file, data] of files) {
    assert.ok(entries.get(`${skillName}/${file}`).equals(data), `${file} changed in the zip`);
  }

  assert.ok(createZip([...files].map(([file, data]) => ({ name: `${skillName}/${file}`, data }))).equals(zip), "the zip is reproducible");
});

/** A scratch folder outside the repo, removed when the test ends. */
function scratch(t) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "dw-skill-"));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));

  return dir;
}

/** Copies llms.txt, the template and sections.json into a scratch folder; returns their paths. */
function scratchSources(t) {
  const dir = scratch(t);
  const sources = { llms: path.join(dir, "llms.txt"), template: path.join(dir, "SKILL.template.md"), sections: path.join(dir, "sections.json") };

  fs.copyFileSync(llmsPath, sources.llms);
  fs.copyFileSync(templatePath, sources.template);
  fs.copyFileSync(sectionsPath, sources.sections);

  return sources;
}

/** Runs fn with console output swallowed, so check() and write() do not clutter the test report. */
function quiet(fn) {
  const { log, error } = console;
  console.log = console.error = () => {};

  try {
    return fn();
  } finally {
    Object.assign(console, { log, error });
  }
}

test("a preamble edit fails the build until preambleSha256 is updated", (t) => {
  const sources = scratchSources(t);
  const llms = fs.readFileSync(sources.llms, "utf8");
  const rule = "Where a name is not in this file, it does not exist";

  assert.ok(llms.indexOf(rule) < llms.indexOf("\n## 1. "), "the rule sits in the preamble");
  fs.writeFileSync(sources.llms, llms.replace(rule, "Where a name is not in this file, it may exist"));

  assert.throws(() => buildSkill(sources), /llms\.txt preamble changed: review SKILL\.template\.md hard rules, then update preambleSha256/);
});

test("a version bump alone does not change the preamble hash", (t) => {
  const sources = scratchSources(t);
  const llms = fs.readFileSync(sources.llms, "utf8");
  const version = /Version (\d+\.\d+\.\d+[\w.-]*) · targets/.exec(llms)[1];

  fs.writeFileSync(sources.llms, llms.split(version).join("99.0.0"));

  assert.match(buildSkill(sources).get("SKILL.md").toString("utf8"), /DynamicWhere\.ex 99\.0\.0/);
});

test("an edit after the preamble does not trip the preamble hash", (t) => {
  const sources = scratchSources(t);
  const llms = fs.readFileSync(sources.llms, "utf8");
  const at = llms.indexOf("\n## 2. ");

  fs.writeFileSync(sources.llms, `${llms.slice(0, at)}\nAn extra line in section 1.\n${llms.slice(at)}`);

  assert.doesNotThrow(() => buildSkill(sources));
});

test("--check fails on any file or folder the build does not produce, and a write removes it", (t) => {
  const dir = path.join(scratch(t), skillName);

  quiet(() => write(files, dir));
  assert.ok(quiet(() => check(files, dir)), "a fresh write passes --check");

  // Each stray, and the path that takes it away again.
  const strays = [
    ["notes.txt", "notes.txt"],
    ["references/extra.json", "references/extra.json"],
    ["references/nested/deep.md", "references/nested"],
    ["scripts/run.sh", "scripts"],
    ["empty/", "empty"],
  ];

  function add(stray) {
    const target = path.join(dir, stray);

    if (stray.endsWith("/")) {
      fs.mkdirSync(target, { recursive: true });
    } else {
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.writeFileSync(target, "stray");
    }
  }

  // One at a time, so each stray fails --check on its own.
  for (const [stray, root] of strays) {
    add(stray);
    assert.equal(quiet(() => check(files, dir)), false, `--check passes with ${stray} in the skill folder`);
    fs.rmSync(path.join(dir, root), { recursive: true });
    assert.ok(quiet(() => check(files, dir)), `removing ${stray} restores a clean folder`);
  }

  strays.forEach(([stray]) => add(stray));
  quiet(() => write(files, dir));

  assert.ok(quiet(() => check(files, dir)), "a write leaves only generated files");
  assert.ok(!fs.existsSync(path.join(dir, "notes.txt")) && !fs.existsSync(path.join(dir, "scripts")));
});
