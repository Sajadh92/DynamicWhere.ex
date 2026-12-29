import Link from "next/link";
import { findAdjacent } from "@/lib/nav";

export default function PageNav({ pathname }: { pathname: string }) {
  const { prev, next } = findAdjacent(pathname);
  if (!prev && !next) return null;

  return (
    <nav aria-label="Previous and next page" data-page-nav className="mt-16 grid grid-cols-1 gap-3 border-t border-[var(--color-border)] pt-8 sm:grid-cols-2">
      {prev ? (
        <Link
          href={prev.link.href}
          className="group flex flex-col rounded-lg border border-[var(--color-border)] bg-[var(--color-panel)] p-4 transition hover:border-[var(--color-border-2)] hover:bg-[var(--color-bg-3)]"
        >
          <span className="text-[12.5px] text-[var(--color-fg-3)]">
            ← Previous
          </span>
          {prev.isNewGroup && (
            <span className="mt-1 text-[12.5px] text-[var(--color-link)]">{prev.link.group}</span>
          )}
          <span className="mt-1 text-[14.5px] font-medium text-[var(--color-fg)] group-hover:text-white">
            {prev.link.title}
          </span>
        </Link>
      ) : (
        <div />
      )}

      {next ? (
        <Link
          href={next.link.href}
          className="group flex flex-col rounded-lg border border-[var(--color-border)] bg-[var(--color-panel)] p-4 text-right transition hover:border-[var(--color-border-2)] hover:bg-[var(--color-bg-3)]"
        >
          <span className="text-[12.5px] text-[var(--color-fg-3)]">
            Next →
          </span>
          {next.isNewGroup && (
            <span className="mt-1 text-[12.5px] text-[var(--color-link)]">{next.link.group}</span>
          )}
          <span className="mt-1 text-[14.5px] font-medium text-[var(--color-fg)] group-hover:text-white">
            {next.link.title}
          </span>
        </Link>
      ) : (
        <div />
      )}
    </nav>
  );
}
