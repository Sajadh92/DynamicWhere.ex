import { createHighlighter, type BundledLanguage, type Highlighter, type ThemeRegistration } from "shiki";

// Code is coloured while the site is built, so a reader's browser runs no highlighter.
//
// Each colour below stands for one class in globals.css (`.t-key` and so on). The theme only has to
// tell the token kinds apart; the colours a reader sees are the ones in the stylesheet.
const KINDS: Record<string, string> = {
  "#000001": "t-key",
  "#000002": "t-str",
  "#000003": "t-num",
  "#000004": "t-type",
  "#000005": "t-fn",
  "#000006": "t-com",
  "#000007": "t-prop",
};

const theme: ThemeRegistration = {
  name: "dynamicwhere",
  type: "dark",
  fg: "#000000",
  bg: "#ffffff",
  settings: [
    { settings: { foreground: "#000000" } },
    { scope: ["keyword", "storage", "constant.language"], settings: { foreground: "#000001" } },
    { scope: ["keyword.operator", "storage.type.generic"], settings: { foreground: "#000000" } },
    { scope: ["keyword.operator.expression"], settings: { foreground: "#000001" } },
    { scope: ["string", "punctuation.definition.string"], settings: { foreground: "#000002" } },
    { scope: ["constant.numeric"], settings: { foreground: "#000003" } },
    { scope: ["entity.name.type", "support.type", "support.class", "entity.name.tag"], settings: { foreground: "#000004" } },
    { scope: ["entity.name.function", "support.function"], settings: { foreground: "#000005" } },
    { scope: ["comment", "punctuation.definition.comment"], settings: { foreground: "#000006" } },
    {
      scope: ["support.type.property-name", "support.type.property-name punctuation", "entity.other.attribute-name"],
      settings: { foreground: "#000007" },
    },
  ],
};

const LANGS: BundledLanguage[] = ["bash", "csharp", "json", "powershell", "sql", "xml"];

let loading: Promise<Highlighter> | null = null;

const escape = (s: string) => s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

/** The code as HTML: plain text with a `<span class="t-…">` around each token that has a colour. */
export async function highlight(code: string, lang: string): Promise<string> {
  const known = LANGS.find((l) => l === lang);
  if (!known) return escape(code);

  loading ??= createHighlighter({ themes: [theme], langs: LANGS });
  const { tokens } = (await loading).codeToTokens(code, { lang: known, theme: "dynamicwhere" });

  return tokens
    .map((line) =>
      line
        .map((t) => {
          const kind = KINDS[t.color?.toLowerCase() ?? ""];
          return kind ? `<span class="${kind}">${escape(t.content)}</span>` : escape(t.content);
        })
        .join(""),
    )
    .join("\n");
}
