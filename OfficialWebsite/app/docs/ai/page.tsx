import fs from "node:fs";
import path from "node:path";
import type { Metadata } from "next";
import Link from "next/link";
import DocPage from "@/components/DocPage";
import { Code } from "@/components/Code";
import Callout from "@/components/Callout";
import CopyBlock from "./CopyBlock";

export const metadata: Metadata = {
  title: "For AI agents — the agent skill and llms.txt",
  description:
    "The complete DynamicWhere.ex reference for coding agents: an agent skill for Claude Code, Claude.ai, Codex, Copilot and Gemini CLI, or a single plain-text llms.txt covering every shape, enum, method, error string, policy attribute, cache setting and trap.",
  keywords: [
    "agent skill",
    "Claude Code plugin",
    "llms.txt",
    "AI coding agent reference",
    "DynamicWhere.ex for Copilot",
    "LLM documentation",
    "EF Core library AI context",
  ],
  alternates: { canonical: "https://doc.dynamicwhere.com/docs/ai/" },
};

/**
 * Read at build time from the same file the site serves at /llms.txt, so the page
 * and the file cannot drift. There is one copy of this reference, not two.
 */
function readReference(): { text: string; lines: number } {
  const text = fs.readFileSync(path.join(process.cwd(), "public", "llms.txt"), "utf8");

  return { text, lines: text.split("\n").length };
}

/**
 * The skill is generated from that same file into ../plugins by build/skill/generate.mjs, so the
 * number of reference files is counted here rather than written into the page.
 */
function countSkillReferences(): number {
  const dir = path.join(process.cwd(), "..", "plugins", "dynamicwhere", "skills", "dynamicwhere", "references");

  return fs.readdirSync(dir).filter((file) => file.endsWith(".md")).length;
}

export default function Page() {
  const { text, lines } = readReference();
  const references = countSkillReferences();

  return (
    <DocPage pathname="/docs/ai">
      <h1>For AI agents</h1>
      <p>
        Most people writing against this library now have an agent open beside
        them. The rest of these docs are written for a human reading one page at a
        time, which is the wrong shape for that: an agent needs the whole surface
        at once, in plain text, with the exact spellings.
      </p>
      <p>
        So there is one reference, in thirty-five sections. It carries every public type
        and member of the four packages, the behaviour behind them, the JSON a
        client sends and receives, every error string, and the traps that produce
        code which compiles and is quietly wrong. An agent that reads it needs no
        other page here.
      </p>
      <p>
        It comes in two forms. The <strong>agent skill</strong> is the first
        choice: the agent reads a short index, then only the parts a task needs.
        Where an agent cannot load skills, <code>llms.txt</code> is the fallback:
        the same text as one file.
      </p>

      <h2 id="skill">Install the skill</h2>

      <h3 id="claude-code">Claude Code</h3>
      <p>
        The skill ships as a plugin from a marketplace in the library&apos;s own
        repository. In a Claude Code session:
      </p>
      <Code lang="text">{`/plugin marketplace add Sajadh92/DynamicWhere.ex
/plugin install dynamicwhere@dynamicwhere-ex`}</Code>
      <p>Or from a terminal:</p>
      <Code lang="bash">{`claude plugin marketplace add Sajadh92/DynamicWhere.ex
claude plugin install dynamicwhere@dynamicwhere-ex`}</Code>
      <p>
        On recent Claude Code versions, one command does both:{" "}
        <code>/plugin install dynamicwhere --marketplace Sajadh92/DynamicWhere.ex</code>.
        After a new release of the library, update the plugin to get the new
        reference:
      </p>
      <Code lang="bash">{`claude plugin update dynamicwhere@dynamicwhere-ex`}</Code>

      <h3 id="claude-ai">Claude.ai</h3>
      <p>
        Download{" "}
        <a href="/skill/dynamicwhere-skill.zip" download>
          dynamicwhere-skill.zip
        </a>
        , then upload it as a custom skill in Claude.ai, as Anthropic&apos;s{" "}
        <a
          href="https://support.claude.com/en/articles/12512198-how-to-create-custom-skills"
          target="_blank"
          rel="noreferrer"
        >
          How to create custom skills
        </a>{" "}
        describes. Skills need code execution to be turned on.
      </p>

      <h3 id="other-agents">Other agents that read SKILL.md</h3>
      <p>
        Unzip the same file into the agent&apos;s skills folder, so that the
        folder holds <code>dynamicwhere/SKILL.md</code>.{" "}
        <code>.agents/skills/</code> in the project works for most of them.
      </p>
      <table>
        <thead>
          <tr><th>Agent</th><th>Project skills folder</th></tr>
        </thead>
        <tbody>
          <tr><td>Codex</td><td><code>.agents/skills/</code></td></tr>
          <tr><td>VS Code and GitHub Copilot</td><td><code>.github/skills/</code></td></tr>
          <tr><td>Gemini CLI</td><td><code>.gemini/skills/</code> or <code>.agents/skills/</code></td></tr>
        </tbody>
      </table>

      <h3 id="how-it-loads">How it loads</h3>
      <p>
        The agent first reads <code>SKILL.md</code>: the hard rules, a route for
        each common task, and a map of the {references} reference files with a
        sentence saying when to read each. It then opens only the files the task
        needs, one per topic. The references are cut from{" "}
        <code>llms.txt</code> byte for byte, so the two never say different
        things.
      </p>

      <h2 id="use">Without the skill: llms.txt</h2>
      <p>Either hand the file over, or let the agent fetch it.</p>
      <Code lang="text">{`Read https://doc.dynamicwhere.com/llms.txt before writing any
DynamicWhere.ex code. It is the complete API surface.`}</Code>
      <p>
        That works with any agent that can read a URL. If yours cannot, use the
        copy button below and paste the file into your context.
      </p>

      <Callout tone="note" title="Why plain text rather than a nicer page">
        What an agent consumes is the text. Syntax highlighting, cards and
        collapsible sections cost context and carry no meaning once the markup is
        stripped. <code>llms.txt</code> is also the path agents and crawlers
        already look for, so pointing at it needs no explanation.
      </Callout>

      <h2 id="contents">What is in it</h2>
      <ul>
        <li>
          <strong>Shapes and results.</strong> Every property of{" "}
          <code>Condition</code>, <code>ConditionGroup</code>,{" "}
          <code>ConditionSet</code>, <code>OrderBy</code>, <code>GroupBy</code>,{" "}
          <code>AggregateBy</code>, <code>PageBy</code>, <code>JoinBy</code>,{" "}
          <code>JoinCondition</code>, <code>Filter</code>,{" "}
          <code>Segment</code> and <code>Summary</code> with its type and default,
          and what each member of the three result types holds.
        </li>
        <li>
          <strong>Enums, verbatim, with their numbers</strong> — the numbers a JSON
          body must send when the host registers no string enum converter —
          including the case-insensitive <code>I</code> variants and the one-
          <code>m</code> spelling of <code>Sumation</code>.
        </li>
        <li>
          <strong>All sixty-one extension methods (the <code>joinSources</code> overloads, <code>Join</code> and the thirteen of <code>From</code> included)</strong> with their real
          signatures, what each one validates, and which have no synchronous or
          in-memory form. Plus the generated predicate for every operator, value
          coercion per <code>DataType</code>, and how field paths resolve.
        </li>
        <li>
          <strong>The JSON on the wire.</strong> Which body binds to which shape,
          casing and enum converters, how <code>values</code> must be typed, the
          result envelope, what rows look like per method, and copy-paste recipes.
        </li>
        <li>
          <strong>Validation and errors.</strong> Every rule in the order it is
          checked, all fifty-four error strings with what raises them, and the
          other exception types a caller can receive.
        </li>
        <li>
          <strong>The policy layer.</strong> All twenty-three attributes with their
          parameters, the six precedence levels, enforcement tier by tier, the
          transform chain with the exact output of every mask and generalize mode,
          the group floor, dynamic rules and stores, the admin API, and all
          twenty-seven policy error codes.
        </li>
        <li>
          <strong>The reflection cache.</strong> Every <code>CacheExpose</code>{" "}
          member, the options and their ranges, the presets, and what eviction
          actually does.
        </li>
        <li>
          <strong>Sixty-four traps</strong> that produce silently wrong code:
          twenty for the query engine, forty-four for policies. A mask without{" "}
          <code>[DwNoOrder]</code> leaking through sorting is the one an agent
          reproduces most often, because the attribute reads as sufficient on its
          own.
        </li>
        <li>
          <strong>Worked examples</strong> for a filter, a summary, a segment, an
          endpoint, a fully protected entity and the policy wiring around it.
        </li>
      </ul>

      <h2 id="file">The file</h2>
      <p>
        This is the exact content served at{" "}
        <a href="/llms.txt" target="_blank" rel="noreferrer">
          /llms.txt
        </a>
        . The page reads it at build time, so the two are never out of step.
      </p>

      <CopyBlock text={text} lines={lines} />

      <Callout tone="warn" title="It says what the library does, not what it should do">
        The reference is written against version 3.9.0 from the source, by
        hand, and checked by running the library, so it states behaviour — including the
        parts that are deliberately blunt, such as neither hashing nor
        tokenization hiding equality. Where a page in these docs disagrees with it,
        the file is the one to trust. For the reasoning behind a rule, the human
        pages carry it: start at{" "}
        <Link href="/docs/policies/use-cases">Use cases</Link> or{" "}
        <Link href="/docs/policies/security">Security</Link>.
      </Callout>
    </DocPage>
  );
}
