import type { Metadata } from "next";
import DocLayout from "@/components/DocLayout";
import Footer from "@/components/Footer";
import { SITE } from "@/lib/nav";
import { docMeta } from "@/lib/seo";

export const metadata: Metadata = docMeta({
  href: "/privacy",
  title: "Privacy",
  description:
    "What the DynamicWhere.ex library, its Claude plugin and this website do with data: none of them sends personal data to its makers.",
});

export default function Page() {
  return (
    <>
      <DocLayout>
        <h1>Privacy</h1>
        <p>Last updated: 22 December 2026.</p>
        <p>
          This page covers three things: the DynamicWhere.ex NuGet packages and this
          website, made by {SITE.author}, and the DynamicWhere.ex plugin for Claude,
          published by{" "}
          <a href="https://jamkhana.com" target="_blank" rel="noreferrer">
            Jamkhana LLC
          </a>
          . None of them sends personal data to either.
        </p>

        <h2 id="plugin">The Claude plugin</h2>
        <p>
          The plugin is a set of Markdown files that Claude reads. It has no hooks,
          scripts or servers, makes no network request, and collects, stores and
          shares nothing. It never receives your prompts, your code or your files.
          What you type to Claude is handled by Anthropic under{" "}
          <a href="https://www.anthropic.com/legal/privacy" target="_blank" rel="noreferrer">
            Anthropic&apos;s own privacy policy
          </a>
          . Anthropic may show Jamkhana LLC usage totals for the plugin, such as the
          number of installs.
        </p>

        <h2 id="library">The library</h2>
        <p>
          The packages run inside your application and have no telemetry. They query
          the database you give them. If you turn on the Redis or EF Core policy
          store, rules and tokens are saved in the store you configure, under your
          control. You decide what your application does with its users&apos; data.
        </p>

        <h2 id="website">This website</h2>
        <p>
          The site has no accounts, forms, advertising or analytics scripts, and its
          own code sets no cookies. It is hosted on Cloudflare, which processes
          technical request data such as IP addresses to deliver and protect the
          site, under{" "}
          <a href="https://www.cloudflare.com/privacypolicy/" target="_blank" rel="noreferrer">
            Cloudflare&apos;s privacy policy
          </a>
          .
        </p>

        <h2 id="others">GitHub and NuGet</h2>
        <p>
          The source code and issues are on GitHub, and the packages are on
          nuget.org. When you use them, their own privacy policies apply. Anything
          you write in a GitHub issue is public, so leave out secrets and personal
          data.
        </p>

        <h2 id="contact">Questions and changes</h2>
        <p>
          Ask in a{" "}
          <a href={`${SITE.repo}/issues`} target="_blank" rel="noreferrer">
            GitHub issue
          </a>
          . If this page changes, the date at the top changes with it, and the
          earlier versions stay in the repository&apos;s history.
        </p>
      </DocLayout>
      <Footer />
    </>
  );
}
