"use client";

import { useEffect, useRef, useState, type MouseEvent } from "react";

/** Copies the <pre> it shares a `.code-wrap` with, so the page does not carry the code twice. */
export default function CopyButton() {
  const [copied, setCopied] = useState(false);
  const button = useRef<HTMLButtonElement>(null);

  // Code wider than its box can be scrolled from the keyboard only if it takes focus. Code that fits
  // stays out of the tab order.
  useEffect(() => {
    const pre = button.current?.closest(".code-wrap")?.querySelector("pre");
    if (!pre) return;
    const watch = new ResizeObserver(() => {
      if (pre.scrollWidth > pre.clientWidth) pre.tabIndex = 0;
      else pre.removeAttribute("tabindex");
    });
    watch.observe(pre);
    return () => watch.disconnect();
  }, []);

  const copy = async (e: MouseEvent<HTMLButtonElement>) => {
    const text = e.currentTarget.closest(".code-wrap")?.querySelector("pre")?.textContent;
    if (!text) return;
    try {
      await navigator.clipboard.writeText(text);
      setCopied(true);
      setTimeout(() => setCopied(false), 1200);
    } catch {}
  };

  return (
    <button ref={button} onClick={copy} className="code-copy" type="button" aria-live="polite">
      {copied ? "Copied" : "Copy"}
    </button>
  );
}
