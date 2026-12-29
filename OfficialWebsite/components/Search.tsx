"use client";

import { useRouter } from "next/navigation";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { search, titlesOnly, type IndexedPage } from "@/lib/search";

let loading: Promise<IndexedPage[]> | null = null;

/** Fetched on the first opening, then kept. Nothing leaves the site: the search runs in the page. */
function loadIndex(): Promise<IndexedPage[]> {
  loading ??= fetch("/search.json")
    .then((r) => (r.ok ? (r.json() as Promise<IndexedPage[]>) : Promise.reject(new Error(String(r.status)))))
    .catch(() => {
      loading = null;
      return titlesOnly();
    });
  return loading;
}

export default function Search() {
  const router = useRouter();
  const dialog = useRef<HTMLDialogElement>(null);
  const list = useRef<HTMLUListElement>(null);
  const [pages, setPages] = useState<IndexedPage[] | null>(null);
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);

  const hits = useMemo(() => (pages ? search(pages, query) : []), [pages, query]);

  const open = useCallback(() => {
    if (dialog.current?.open) return;
    dialog.current?.showModal();
    loadIndex().then(setPages);
  }, []);

  const close = useCallback(() => dialog.current?.close(), []);

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const typing = (e.target as HTMLElement | null)?.closest?.("input, textarea, select, [contenteditable]");
      if ((e.key.toLowerCase() === "k" && (e.metaKey || e.ctrlKey)) || (e.key === "/" && !typing)) {
        e.preventDefault();
        open();
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open]);

  useEffect(() => {
    list.current?.children[active]?.scrollIntoView({ block: "nearest" });
  }, [active]);

  const go = (href: string) => {
    close();
    router.push(href);
  };

  const onKeyDown = (e: React.KeyboardEvent) => {
    if (hits.length === 0) return;
    if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      setActive((n) => (n + (e.key === "ArrowDown" ? 1 : -1) + hits.length) % hits.length);
    } else if (e.key === "Enter") {
      e.preventDefault();
      go(hits[active].href);
    }
  };

  return (
    <>
      <button
        type="button"
        onClick={open}
        aria-label="Search the docs"
        aria-keyshortcuts="Control+K Meta+K /"
        className="flex h-9 items-center gap-2 rounded-md border border-[var(--color-border)] bg-[var(--color-panel)] px-2.5 text-[12.5px] text-[var(--color-fg-2)] transition hover:border-[var(--color-border-2)] hover:text-white"
      >
        <SearchIcon />
        <span className="hidden lg:inline">Search docs</span>
        <span className="hidden lg:inline">
          <kbd className="kbd">/</kbd>
        </span>
      </button>

      <dialog
        ref={dialog}
        aria-label="Search the docs"
        className="search-dialog"
        // The dialog's own box has no padding, so a click whose target is the dialog is on the backdrop.
        onClick={(e) => e.target === dialog.current && close()}
      >
        <div className="flex items-center gap-3 border-b border-[var(--color-border)] px-4 text-[var(--color-fg-3)]">
          <SearchIcon />
          <input
            autoFocus
            type="search"
            role="combobox"
            aria-expanded={hits.length > 0}
            aria-controls="search-hits"
            aria-activedescendant={hits.length > 0 ? `search-hit-${active}` : undefined}
            aria-label="Search the docs"
            autoComplete="off"
            spellCheck={false}
            placeholder="A method, an error, an attribute…"
            value={query}
            onChange={(e) => {
              setQuery(e.target.value);
              setActive(0);
            }}
            onKeyDown={onKeyDown}
            className="h-13 min-w-0 flex-1 bg-transparent py-3.5 text-[16px] text-[var(--color-fg)] outline-none placeholder:text-[var(--color-fg-3)]"
          />
          <button type="button" onClick={close} className="kbd" aria-label="Close search">
            Esc
          </button>
        </div>

        <ul ref={list} id="search-hits" role="listbox" aria-label="Results" className="max-h-[60vh] overflow-y-auto p-2">
          {hits.map((h, i) => (
            <li key={h.href} id={`search-hit-${i}`} role="option" aria-selected={i === active}>
              <a
                href={h.href}
                tabIndex={-1}
                onMouseMove={() => i !== active && setActive(i)}
                onClick={(e) => {
                  if (e.metaKey || e.ctrlKey || e.shiftKey) return;
                  e.preventDefault();
                  go(h.href);
                }}
                className={`block rounded-lg px-3 py-2.5 ${i === active ? "bg-[var(--color-accent-soft)]" : ""}`}
              >
                <span className="block text-[14px] font-medium text-white">
                  {h.heading || h.page}
                  {h.heading && <span className="ml-2 text-[12px] font-normal text-[var(--color-fg-2)]">{h.page}</span>}
                </span>
                <span className="mt-0.5 block truncate text-[12.5px] text-[var(--color-fg-2)]">{h.snippet}</span>
              </a>
            </li>
          ))}
        </ul>

        <p role="status" className="px-5 pb-4 text-[13px] text-[var(--color-fg-2)] empty:hidden">
          {status(pages !== null, query.trim(), hits.length)}
        </p>
      </dialog>
    </>
  );
}

function status(ready: boolean, query: string, count: number): string {
  if (!query) return "Type to search every page.";
  if (!ready) return "Loading…";
  if (count === 0) return `Nothing found for “${query}”. Try fewer or shorter words.`;
  return "";
}

function SearchIcon() {
  return (
    <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" aria-hidden="true" className="shrink-0">
      <circle cx="11" cy="11" r="7" />
      <path d="m20 20-3.8-3.8" />
    </svg>
  );
}
