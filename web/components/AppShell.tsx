"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect } from "react";
import { ApiError } from "@/lib/api";
import { useActiveSession, useMe } from "@/lib/queries";
import { formatClock } from "@/lib/timer";
import { useElapsed } from "@/lib/useNow";
import { PwaStatus, useOnline } from "./PwaStatus";

const NAV = [
  { href: "/", label: "Today", icon: "M12 3v2m0 14v2m9-9h-2M5 12H3m14.36-6.36-1.41 1.41M7.05 16.95l-1.41 1.41m0-12.72 1.41 1.41m9.9 9.9 1.41 1.41M16 12a4 4 0 1 1-8 0 4 4 0 0 1 8 0Z" },
  { href: "/focus", label: "Focus", icon: "M12 7v5l3 2m6-2a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z" },
  { href: "/week", label: "Week", icon: "M8 3v3m8-3v3M4 9h16M5 5h14a1 1 0 0 1 1 1v13a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z" },
  { href: "/insights", label: "Insights", icon: "M4 20V10m6 10V4m6 16v-7m4 7H2" },
  { href: "/manage", label: "Manage", icon: "M4 6h16M4 12h10M4 18h7" },
  { href: "/settings", label: "Settings", icon: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6Zm7.4-3a7.4 7.4 0 0 0-.1-1.2l2-1.6-2-3.4-2.4 1a7.6 7.6 0 0 0-2-1.2L14.5 3h-5l-.4 2.6a7.6 7.6 0 0 0-2 1.2l-2.4-1-2 3.4 2 1.6a7.4 7.4 0 0 0 0 2.4l-2 1.6 2 3.4 2.4-1a7.6 7.6 0 0 0 2 1.2l.4 2.6h5l.4-2.6a7.6 7.6 0 0 0 2-1.2l2.4 1 2-3.4-2-1.6c.1-.4.1-.8.1-1.2Z" },
];

// The phone tab bar has room for five: Manage and Settings live under "More".
const MORE = { href: "/more", label: "More", icon: "M5 12h.01M12 12h.01M19 12h.01" };
const PHONE_NAV = [...NAV.filter((n) => n.href !== "/manage" && n.href !== "/settings"), MORE];

function Icon({ d }: { d: string }) {
  return (
    <svg aria-hidden="true" viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round">
      <path d={d} />
    </svg>
  );
}

function isActive(pathname: string, href: string) {
  if (href === "/") return pathname === "/" || pathname.startsWith("/day");
  if (href === "/focus") return pathname.startsWith("/focus") || pathname.startsWith("/sessions");
  if (href === "/more") return ["/more", "/manage", "/settings"].some((p) => pathname.startsWith(p));
  return pathname.startsWith(href);
}

/** Shown on every screen except Focus while a session is running or paused. */
function ActiveSessionBanner() {
  const active = useActiveSession();
  const elapsed = useElapsed(active.data, active.dataUpdatedAt);
  const s = active.data;
  if (!s) return null;
  return (
    <Link
      href="/focus"
      className="hero mb-4 flex items-center gap-3 px-4 py-3 hover:opacity-95"
      aria-label={`Focus session ${s.state === "Paused" ? "paused" : "running"}: ${s.label ?? "focus time"}, ${formatClock(elapsed)}. Open focus.`}
    >
      {/* Amber timer highlight (3.5:1 on forest); the "Paused · " text and aria-label carry the state. */}
      <span aria-hidden="true" className={`size-2.5 rounded-full ${s.state === "Running" ? "animate-pulse bg-highlight" : "bg-hero-muted"}`} />
      <span className="min-w-0 flex-1 truncate text-sm font-medium">
        {s.state === "Paused" ? "Paused · " : ""}{s.label ?? "Focus time"}
      </span>
      <span className="font-mono text-sm font-semibold tabular-nums">{formatClock(elapsed)}</span>
    </Link>
  );
}

export function AppShell({ children }: { children: React.ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const isLogin = pathname.startsWith("/login");
  const me = useMe();
  const online = useOnline();

  const unauthorized = me.error instanceof ApiError && me.error.status === 401;
  useEffect(() => {
    if (!isLogin && unauthorized) router.replace("/login");
  }, [isLogin, unauthorized, router]);

  if (isLogin) return <>{children}</>;

  if (me.isPending || unauthorized) {
    return (
      <div className="flex min-h-dvh items-center justify-center text-muted" role="status">
        Loading…
      </div>
    );
  }

  return (
    <div className="min-h-dvh md:flex">
      {/* Forest sidebar: the brand's strongest surface. Active item is a cream pill (7:1); idle items 4.9:1. */}
      <nav aria-label="Main" className="sticky top-0 hidden h-dvh w-60 shrink-0 flex-col gap-1 bg-nav p-4 md:flex">
        <p className="display mb-6 flex items-center gap-3 px-2 pt-1 text-2xl font-semibold text-hero-fg">
          {/* eslint-disable-next-line @next/next/no-img-element -- static export, decorative brand mark */}
          <img src="/icons/daymark.svg" alt="" width={36} height={36} className="size-9 rounded-xl ring-1 ring-hero-fg/25" />
          Daymark
        </p>
        {NAV.map((n) => (
          <Link
            key={n.href}
            href={n.href}
            aria-current={isActive(pathname, n.href) ? "page" : undefined}
            className="flex items-center gap-3 rounded-full px-4 py-2.5 text-sm font-medium text-nav-fg transition-colors hover:bg-hero-fg/10 hover:text-hero-fg aria-[current=page]:bg-nav-active-bg aria-[current=page]:font-semibold aria-[current=page]:text-nav-active-fg"
          >
            <Icon d={n.icon} />
            {n.label}
          </Link>
        ))}
      </nav>

      <main className="mx-auto w-full max-w-3xl px-4 pt-[max(1rem,env(safe-area-inset-top))] pb-28 md:px-8 md:pt-8 md:pb-12">
        <PwaStatus />
        {me.isError && !unauthorized && online && (
          <p role="alert" className="card mb-4 border-warn bg-warn-soft p-3 text-sm text-warn">
            Can&apos;t reach the server right now. Showing what we can.
          </p>
        )}
        {!pathname.startsWith("/focus") && <ActiveSessionBanner />}
        {children}
      </main>

      <nav
        aria-label="Main"
        className="fixed inset-x-0 bottom-0 z-20 grid grid-cols-5 border-t border-border bg-surface/95 px-1 pt-1.5 pb-[max(0.375rem,env(safe-area-inset-bottom))] backdrop-blur md:hidden"
      >
        {PHONE_NAV.map((n) => (
          <Link
            key={n.href}
            href={n.href}
            aria-current={isActive(pathname, n.href) ? "page" : undefined}
            className="group flex flex-col items-center gap-0.5 text-[11px] font-medium text-muted aria-[current=page]:font-semibold aria-[current=page]:text-accent"
          >
            {/* Active tab: sage pill behind the icon (forest on sage 6:1) plus a bold label, not color alone. */}
            <span className="flex h-7 w-12 items-center justify-center rounded-full transition-colors group-aria-[current=page]:bg-sage">
              <Icon d={n.icon} />
            </span>
            {n.label}
          </Link>
        ))}
      </nav>
    </div>
  );
}
