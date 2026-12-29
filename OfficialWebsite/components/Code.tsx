import CopyButton from "./CopyButton";
import { highlight } from "@/lib/highlight";

export async function Code({
  children,
  lang = "text",
}: {
  children: string;
  lang?: string;
}) {
  return (
    <div className="code-wrap code-block min-w-0">
      <pre>
        <code className={`language-${lang}`} dangerouslySetInnerHTML={{ __html: await highlight(children, lang) }} />
      </pre>
      <CopyButton />
    </div>
  );
}
