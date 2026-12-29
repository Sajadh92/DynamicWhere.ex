"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { NAV } from "@/lib/nav";
import { useEffect, useId, useRef, useState } from "react";

function normalizePath(p: string): string {
  if (!p) return "/";
  if (p.length > 1 && p.endsWith("/")) return p.slice(0, -1);
  return p;
}

/**
 * The nearest ancestor that actually scrolls, or null when nothing does.
 *
 * This exists because `scrollIntoView` scrolls *every* scrollable ancestor, the
 * window included. Centring a link low in the sidebar therefore scrolled the
 * page down as well, sliding the sticky header half out of view on every load
 * and every navigation. Scrolling this box directly cannot move the window.
 */
function scrollBoxOf(el: HTMLElement): HTMLElement | null {
  let node = el.parentElement;

  while (node) {
    const overflow = getComputedStyle(node).overflowY;

    if ((overflow === "auto" || overflow === "scroll") && node.scrollHeight > node.clientHeight) {
      return node;
    }

    node = node.parentElement;
  }

  return null;
}

export default function Sidebar({ onNavigate }: { onNavigate?: () => void }) {
  const rawPathname = usePathname();
  const pathname = normalizePath(rawPathname || "/");
  const [query, setQuery] = useState("");
  const [opened, setOpened] = useState<Record<string, boolean>>({});
  const activeRef = useRef<HTMLAnchorElement | null>(null);
  const listId = useId();
  const initialPathRef = useRef(pathname);

  useEffect(() => {
    if (pathname === initialPathRef.current) return;
    onNavigate?.();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pathname]);

  // Centre the active link in the sidebar's own scroll box, and nowhere else.
  useEffect(() => {
    const el = activeRef.current;
    if (!el) return;

    // Defer to next frame so layout is settled.
    const frame = requestAnimationFrame(() => {
      const box = scrollBoxOf(el);
      if (!box) return;

      const link = el.getBoundingClientRect();
      const view = box.getBoundingClientRect();

      box.scrollTo({
        top: box.scrollTop + link.top - view.top - (box.clientHeight - link.height) / 2,
        behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches
          ? "auto"
          : "smooth",
      });
    });

    return () => cancelAnimationFrame(frame);
  }, [pathname]);

  const filtered = NAV.map((g) => ({
    ...g,
    links: g.links.filter((l) =>
      query ? l.title.toLowerCase().includes(query.toLowerCase()) : true,
    ),
  })).filter((g) => g.links.length > 0);

  return (
    <nav aria-label="Docs" className="flex flex-col gap-1 px-3 pb-12 pt-4 text-sm">
      <div className="px-2 pb-3">
        <input
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Filter pages…"
          aria-label="Filter pages by title"
          className="w-full rounded-md border border-[var(--color-border)] bg-[var(--color-bg-2)] px-3 py-1.5 text-[13px] text-[var(--color-fg-2)] outline-none placeholder:text-[var(--color-fg-3)] focus:border-[var(--color-accent)] focus:ring-1 focus:ring-[var(--color-accent)]"
        />
      </div>

      {filtered.map((group) => {
        const current = group.links.some((l) => l.href === pathname);
        // Closed by default, or a hundred links stand in one column. A filter opens every match.
        const open = query !== "" || (opened[group.title] ?? (current || group === filtered[0]));
        const id = `${listId}-${group.title.replace(/\W+/g, "-")}`;

        return (
          <div key={group.title}>
            <button
              type="button"
              aria-expanded={open}
              aria-controls={id}
              onClick={() => setOpened((o) => ({ ...o, [group.title]: !open }))}
              className="side-section"
            >
              {group.title}
              <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                <path d="m9 6 6 6-6 6" />
              </svg>
            </button>
            {/* Hidden, not left out: a crawler still finds every page from every page. */}
            <div id={id} hidden={!open} className="side-links">
              {group.links.map((link) => {
                const active = pathname === link.href;
                return (
                  <Link
                    key={link.href}
                    href={link.href}
                    ref={active ? activeRef : undefined}
                    aria-current={active ? "page" : undefined}
                    onClick={active ? onNavigate : undefined}
                    className={`side-link ${active ? "active" : ""}`}
                  >
                    <span className="truncate">{link.title}</span>
                  </Link>
                );
              })}
            </div>
          </div>
        );
      })}

      {filtered.length === 0 && (
        <p className="px-3 py-2 text-[13px] text-[var(--color-fg-2)]">No page has that in its title.</p>
      )}
    </nav>
  );
}
