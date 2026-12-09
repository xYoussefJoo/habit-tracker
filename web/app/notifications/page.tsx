"use client";

import Link from "next/link";
import { LoadState, PageHeader } from "@/components/ui";
import { useInbox, useMarkRead } from "@/lib/queries";

function when(iso: string): string {
  return new Date(iso).toLocaleString("en-GB", { weekday: "short", day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });
}

export default function NotificationsPage() {
  const inbox = useInbox();
  const mark = useMarkRead();

  return (
    <>
      <PageHeader title="Notifications">
        {(inbox.data?.unread ?? 0) > 0 && (
          <button type="button" className="btn-outline" disabled={mark.isPending} onClick={() => mark.mutate(null)}>
            Mark all as read
          </button>
        )}
      </PageHeader>

      {!inbox.data ? (
        <LoadState isPending={inbox.isPending} error={inbox.error} />
      ) : inbox.data.items.length === 0 ? (
        <p className="card p-4 text-sm text-muted">Nothing here yet. Reminders you receive will also show up here.</p>
      ) : (
        <ul className="card divide-y divide-border">
          {inbox.data.items.map((n) => (
            <li key={n.id}>
              <Link
                href={n.url}
                onClick={() => !n.isRead && mark.mutate(n.id)}
                className="flex gap-3 p-3 hover:bg-surface-2"
              >
                <span aria-hidden="true" className={`mt-1.5 size-2 shrink-0 rounded-full ${n.isRead ? "bg-transparent" : "bg-accent"}`} />
                <span className="min-w-0 flex-1">
                  <span className={`block ${n.isRead ? "" : "font-semibold"}`}>
                    {!n.isRead && <span className="sr-only">Unread: </span>}
                    {n.title}
                  </span>
                  <span className="block text-sm text-muted">{n.body}</span>
                  <span className="mt-0.5 block text-xs text-muted">{when(n.createdAt)}</span>
                </span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
