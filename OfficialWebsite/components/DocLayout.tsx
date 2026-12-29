"use client";

import { useEffect, useRef, useState } from "react";
import Sidebar from "./Sidebar";
import Header from "./Header";
import Toc from "./Toc";

export default function DocLayout({ children }: { children: React.ReactNode }) {
  const [mobileOpen, setMobileOpen] = useState(false);
  const drawer = useRef<HTMLDialogElement>(null);

  // A native <dialog>, as in the search box: the browser traps focus and closes it on Escape.
  useEffect(() => {
    if (mobileOpen) drawer.current?.showModal();
  }, [mobileOpen]);

  return (
    <>
      <Header onToggleMobileNav={() => setMobileOpen(true)} />

      <div className="mx-auto flex max-w-[1400px] gap-0 px-0 lg:px-6">
        {/* Sidebar — desktop */}
        <aside className="sticky top-14 hidden h-[calc(100vh-3.5rem)] w-[260px] shrink-0 overflow-y-auto border-r border-[var(--color-border)] lg:block">
          <Sidebar />
        </aside>

        {/* Sidebar — mobile drawer */}
        {mobileOpen && (
          <dialog
            ref={drawer}
            aria-label="Navigation"
            className="nav-drawer"
            onClose={() => setMobileOpen(false)}
            // The drawer's own box has no padding, so a click whose target is the dialog is on the backdrop.
            onClick={(e) => e.target === drawer.current && drawer.current.close()}
          >
            <div className="flex h-14 items-center justify-between border-b border-[var(--color-border)] px-4">
              <span className="text-sm font-semibold text-white">Navigation</span>
              <button
                type="button"
                onClick={() => drawer.current?.close()}
                aria-label="Close navigation"
                className="grid h-9 w-9 place-items-center rounded-md border border-[var(--color-border)] text-[var(--color-fg-2)]"
              >
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
                  <line x1="18" y1="6" x2="6" y2="18" />
                  <line x1="6" y1="6" x2="18" y2="18" />
                </svg>
              </button>
            </div>
            <Sidebar onNavigate={() => drawer.current?.close()} />
          </dialog>
        )}

        <main id="main" tabIndex={-1} className="min-w-0 flex-1 px-4 py-8 lg:px-10 lg:py-12">
          <article className="prose-doc mx-auto max-w-[820px]">{children}</article>
        </main>

        <aside className="sticky top-14 hidden h-[calc(100vh-3.5rem)] w-[216px] shrink-0 overflow-y-auto py-12 xl:block">
          <Toc />
        </aside>
      </div>
    </>
  );
}
