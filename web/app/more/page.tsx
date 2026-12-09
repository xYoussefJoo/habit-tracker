import Link from "next/link";
import { PageHeader } from "@/components/ui";

// Phone-only hub for the screens that don't fit in the 5-tab bar (the desktop sidebar lists them directly).
const LINKS = [
  { href: "/manage", title: "Manage", text: "Habits, schedules, areas, archived items" },
  { href: "/sessions", title: "Focus history", text: "Past sessions, manual add and edits" },
  { href: "/settings", title: "Settings", text: "Your day, export your data, sign out" },
];

export default function MorePage() {
  return (
    <>
      <PageHeader title="More" />
      <ul className="card divide-y divide-border">
        {LINKS.map((l) => (
          <li key={l.href}>
            <Link href={l.href} className="flex items-center justify-between gap-3 p-4 hover:bg-surface-2">
              <span>
                <span className="block font-medium">{l.title}</span>
                <span className="block text-sm text-muted">{l.text}</span>
              </span>
              <span aria-hidden="true" className="text-muted">→</span>
            </Link>
          </li>
        ))}
      </ul>
    </>
  );
}
