import type { Metadata } from "next";
import Link from "next/link";
import DocLayout from "@/components/DocLayout";
import Footer from "@/components/Footer";
import { SITE } from "@/lib/nav";
import { docMeta } from "@/lib/seo";

export const metadata: Metadata = docMeta({
  href: "/terms",
  title: "Terms of use",
  description:
    "The terms for the DynamicWhere.ex library, its Claude plugin and this website: free under the MIT license, provided as is.",
});

export default function Page() {
  return (
    <>
      <DocLayout>
        <h1>Terms of use</h1>
        <p>Last updated: 22 December 2026.</p>
        <p>
          These terms cover the DynamicWhere.ex NuGet packages and this website, made
          by {SITE.author}, and the DynamicWhere.ex plugin for Claude, published by{" "}
          <a href="https://jamkhana.com" target="_blank" rel="noreferrer">
            Jamkhana LLC
          </a>
          .
        </p>

        <h2 id="license">License</h2>
        <p>
          The packages, the plugin and the source of this site are free under the{" "}
          <a href={`${SITE.repo}/blob/master/LICENSE`} target="_blank" rel="noreferrer">
            MIT license
          </a>
          , for personal and commercial use. Where this page and the license differ,
          the license wins.
        </p>

        <h2 id="as-is">No warranty</h2>
        <p>
          Everything is provided as is, without warranty of any kind, as the license
          says. The plugin helps Claude write code, and Claude can still make
          mistakes. Review and test the code before you use it, above all code that
          controls who can see which data.
        </p>

        <h2 id="cost">Cost and accounts</h2>
        <p>
          There is no charge, account or key. Claude, NuGet, GitHub and your
          database are separate services with terms of their own.
        </p>

        <h2 id="names">Names</h2>
        <p>
          The project is independent. It is not made or endorsed by Anthropic or
          Microsoft. Claude, .NET and other names belong to their owners.
        </p>

        <h2 id="contact">Questions and changes</h2>
        <p>
          Ask in a{" "}
          <a href={`${SITE.repo}/issues`} target="_blank" rel="noreferrer">
            GitHub issue
          </a>
          . If these terms change, the date at the top changes with them. See also
          the <Link href="/privacy">privacy page</Link>.
        </p>
      </DocLayout>
      <Footer />
    </>
  );
}
