import fs from "node:fs";
import path from "node:path";
import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import { SITE } from "@/lib/nav";
import { docMeta } from "@/lib/seo";

export const metadata: Metadata = docMeta({
  href: "/docs/changelog",
  title: "Changelog",
  description: `What changed in each release of DynamicWhere.ex, newest first. Latest: ${SITE.version}.`,
});

type Release = { version: string; paragraphs: string[] };

/**
 * The notes NuGet shows for the package, read at build time from the project file that carries them.
 * build/check-version.ps1 refuses a release whose notes do not open with its own version, so this
 * page cannot fall behind the package.
 */
function readReleases(): Release[] {
  const csproj = fs.readFileSync(
    path.join(process.cwd(), "..", "DynamicWhere.ex", "DynamicWhere.ex.csproj"),
    "utf8",
  );
  const notes = csproj.match(/<PackageReleaseNotes>([\s\S]*?)<\/PackageReleaseNotes>/)?.[1];
  if (!notes) throw new Error("changelog: no <PackageReleaseNotes> in DynamicWhere.ex.csproj");

  const text = notes
    .replace(/\r/g, "")
    .replace(/&lt;/g, "<")
    .replace(/&gt;/g, ">")
    .replace(/&quot;/g, '"')
    .replace(/&amp;/g, "&");

  return text
    .split(/^\s*v(?=\d+\.\d+\.\d+ — )/m)
    .slice(1)
    .map((block) => {
      const [version, body] = block.split(/ — ([\s\S]*)/);
      return { version, paragraphs: body.split(/\n\s*\n/).map((p) => p.trim()).filter(Boolean) };
    });
}

/** GitHub releases start at 3.0.0. Earlier versions are on NuGet only. */
function releaseLink(version: string): { href: string; label: string } {
  return Number(version.split(".")[0]) >= 3
    ? { href: `${SITE.repo}/releases/tag/v${version}`, label: "Full notes on GitHub" }
    : { href: `${SITE.nuget}/${version}`, label: "This version on NuGet" };
}

export default function Page() {
  const releases = readReleases();

  return (
    <DocPage pathname="/docs/changelog">
      <h1>Changelog</h1>
      <p>
        {releases.length} releases, newest first, in the words of the package&apos;s own release notes.
        For what a change means to code you already have, read{" "}
        <Link href="/docs/breaking-changes">Breaking Changes &amp; Limits</Link>.
      </p>
      <Code lang="bash">{`dotnet add package DynamicWhere.ex --version ${SITE.version}`}</Code>

      {releases.map(({ version, paragraphs }) => {
        const link = releaseLink(version);

        return (
          <section key={version}>
            <h2 id={`v${version.replace(/\./g, "-")}`}>v{version}</h2>
            {paragraphs.map((p, i) => {
              const [, label, rest] = p.match(/^((?:New|Fixed|Changed|Security)[^:.]{0,40}:)([\s\S]*)$/) ?? [];
              return <p key={i}>{label ? <><strong>{label}</strong>{rest}</> : p}</p>;
            })}
            <p>
              <a href={link.href} target="_blank" rel="noreferrer">
                {link.label}
              </a>
            </p>
          </section>
        );
      })}
    </DocPage>
  );
}
