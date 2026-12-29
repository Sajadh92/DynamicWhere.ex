"use client";

import { useEffect, useState } from "react";

type Entry = { id: string; text: string };

/** "On this page": the h2 headings of the article, with the one being read marked. */
export default function Toc() {
  const [entries, setEntries] = useState<Entry[]>([]);
  const [active, setActive] = useState("");

  useEffect(() => {
    const headings = [...document.querySelectorAll<HTMLElement>("article h2[id]")];
    setEntries(headings.map((h) => ({ id: h.id, text: h.textContent ?? "" })));
    if (headings.length === 0) return;

    // The heading being read is the last one above a line a little below the sticky header.
    let frame = 0;
    const update = () => {
      frame = 0;
      const atEnd = window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 2;
      const passed = headings.filter((h) => h.getBoundingClientRect().top <= 140);
      setActive((atEnd ? headings[headings.length - 1] : passed[passed.length - 1])?.id ?? "");
    };
    const onScroll = () => {
      frame ||= requestAnimationFrame(update);
    };

    update();
    window.addEventListener("scroll", onScroll, { passive: true });
    return () => {
      window.removeEventListener("scroll", onScroll);
      cancelAnimationFrame(frame);
    };
  }, []);

  if (entries.length < 2) return null;

  return (
    <nav aria-label="On this page">
      <div className="px-3 text-[13px] font-semibold text-white">On this page</div>
      <ul className="mt-3 border-l border-[var(--color-border)]">
        {entries.map((e) => (
          <li key={e.id}>
            <a href={`#${e.id}`} aria-current={e.id === active ? "location" : undefined} className="toc-link">
              {e.text}
            </a>
          </li>
        ))}
      </ul>
    </nav>
  );
}
