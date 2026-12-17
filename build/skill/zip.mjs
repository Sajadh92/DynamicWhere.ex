// A minimal zip writer for the agent skill download, on node:zlib alone.
//
// The output is reproducible: entries are sorted, every timestamp is 1980-01-01 00:00, and names
// carry the UTF-8 flag. claude.ai wants the skill folder at the root of the archive, so callers pass
// the folder name as the root and every entry is written beneath it.

import fs from "node:fs";
import path from "node:path";
import { deflateRawSync } from "node:zlib";

const crcTable = (() => {
  const table = new Uint32Array(256);

  for (let n = 0; n < 256; n++) {
    let c = n;

    for (let k = 0; k < 8; k++) {
      c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    }

    table[n] = c >>> 0;
  }

  return table;
})();

export function crc32(bytes) {
  let crc = 0xffffffff;

  for (const byte of bytes) {
    crc = crcTable[(crc ^ byte) & 0xff] ^ (crc >>> 8);
  }

  return (crc ^ 0xffffffff) >>> 0;
}

const dosTime = 0; // 00:00:00
const dosDate = (0 << 9) | (1 << 5) | 1; // 1980-01-01
const utf8Flag = 0x0800;
const deflate = 8;
const versionNeeded = 20;
const versionMadeBy = (3 << 8) | 20; // Unix, zip 2.0
const fileMode = (0o100644 << 16) >>> 0;

/**
 * Builds a zip archive in memory.
 * @param {Array<{ name: string, data: Buffer }>} entries names use forward slashes
 * @returns {Buffer}
 */
export function createZip(entries) {
  const sorted = [...entries].sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
  const local = [];
  const central = [];
  let offset = 0;

  for (const { name, data } of sorted) {
    const nameBytes = Buffer.from(name, "utf8");
    const compressed = deflateRawSync(data, { level: 9 });
    const crc = crc32(data);

    const header = Buffer.alloc(30);
    header.writeUInt32LE(0x04034b50, 0);
    header.writeUInt16LE(versionNeeded, 4);
    header.writeUInt16LE(utf8Flag, 6);
    header.writeUInt16LE(deflate, 8);
    header.writeUInt16LE(dosTime, 10);
    header.writeUInt16LE(dosDate, 12);
    header.writeUInt32LE(crc, 14);
    header.writeUInt32LE(compressed.length, 18);
    header.writeUInt32LE(data.length, 22);
    header.writeUInt16LE(nameBytes.length, 26);
    header.writeUInt16LE(0, 28);

    const record = Buffer.alloc(46);
    record.writeUInt32LE(0x02014b50, 0);
    record.writeUInt16LE(versionMadeBy, 4);
    record.writeUInt16LE(versionNeeded, 6);
    record.writeUInt16LE(utf8Flag, 8);
    record.writeUInt16LE(deflate, 10);
    record.writeUInt16LE(dosTime, 12);
    record.writeUInt16LE(dosDate, 14);
    record.writeUInt32LE(crc, 16);
    record.writeUInt32LE(compressed.length, 20);
    record.writeUInt32LE(data.length, 24);
    record.writeUInt16LE(nameBytes.length, 28);
    record.writeUInt16LE(0, 30); // extra length
    record.writeUInt16LE(0, 32); // comment length
    record.writeUInt16LE(0, 34); // disk number
    record.writeUInt16LE(0, 36); // internal attributes
    record.writeUInt32LE(fileMode, 38);
    record.writeUInt32LE(offset, 42);

    local.push(header, nameBytes, compressed);
    central.push(record, nameBytes);
    offset += header.length + nameBytes.length + compressed.length;
  }

  const centralBytes = Buffer.concat(central);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(0, 4);
  end.writeUInt16LE(0, 6);
  end.writeUInt16LE(sorted.length, 8);
  end.writeUInt16LE(sorted.length, 10);
  end.writeUInt32LE(centralBytes.length, 12);
  end.writeUInt32LE(offset, 16);
  end.writeUInt16LE(0, 20);

  return Buffer.concat([...local, centralBytes, end]);
}

/** Every file under dir, as forward-slash paths relative to it. */
function listFiles(dir, prefix = "") {
  return fs.readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const relative = prefix ? `${prefix}/${entry.name}` : entry.name;

    if (entry.isDirectory()) {
      return listFiles(path.join(dir, entry.name), relative);
    }

    return entry.isFile() ? [relative] : [];
  });
}

/**
 * Zips a folder with every entry beneath root/.
 * @param {string} dir the folder to zip
 * @param {string} root the folder name the archive opens to
 * @returns {Buffer}
 */
export function zipDirectory(dir, root) {
  return createZip(listFiles(dir).map((file) => ({
    name: `${root}/${file}`,
    data: fs.readFileSync(path.join(dir, ...file.split("/"))),
  })));
}
