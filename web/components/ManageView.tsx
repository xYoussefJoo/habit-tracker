"use client";

import { useState } from "react";
import { errorMessage } from "@/lib/api";
import { useAreas, useDay, useDeleteArea, useDeleteHabit, useHabits, useSaveArea, useSaveHabit, useSettings } from "@/lib/queries";
import { describeSchedule } from "@/lib/schedule";
import type { Area, Habit, HabitInput } from "@/lib/types";
import { HabitForm } from "./HabitForm";
import { LoadState, PageHeader, Section } from "./ui";

type Tab = "habits" | "areas" | "archived";

const habitInput = (h: Habit, changes: Partial<HabitInput>): HabitInput => ({
  title: h.title,
  goal: h.goal,
  kind: h.kind,
  targetMinutes: h.targetMinutes,
  areaId: h.areaId,
  reminderTime: h.reminderTime,
  sortOrder: h.sortOrder,
  isArchived: h.isArchived,
  ...changes,
});

export function ManageView() {
  const [tab, setTab] = useState<Tab>("habits");
  const tabs: { id: Tab; label: string }[] = [
    { id: "habits", label: "Habits" },
    { id: "areas", label: "Areas" },
    { id: "archived", label: "Archived" },
  ];

  return (
    <>
      <PageHeader title="Manage" />
      <div role="tablist" aria-label="Manage" className="mb-5 inline-flex rounded-xl bg-surface-2 p-1">
        {tabs.map((t) => (
          <button
            key={t.id}
            role="tab"
            id={`tab-${t.id}`}
            aria-selected={tab === t.id}
            aria-controls={`panel-${t.id}`}
            onClick={() => setTab(t.id)}
            className="rounded-lg px-4 py-1.5 text-sm text-muted aria-selected:bg-surface aria-selected:font-semibold aria-selected:text-text aria-selected:shadow-sm"
          >
            {t.label}
          </button>
        ))}
      </div>
      <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
        {tab === "habits" && <HabitsPanel />}
        {tab === "areas" && <AreasPanel />}
        {tab === "archived" && <ArchivedPanel />}
      </div>
    </>
  );
}

function HabitsPanel() {
  const habits = useHabits(false);
  const areas = useAreas();
  const settings = useSettings();
  const today = useDay(null).data?.today;
  const save = useSaveHabit();
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const [error, setError] = useState<string | null>(null);

  if (!habits.data || !today) return <LoadState isPending={habits.isPending || !today} error={habits.error} />;
  const areaById = new Map(areas.data?.map((a) => [a.id, a]));

  return (
    <>
      {error && <p role="alert" className="mb-3 text-sm text-danger">{error}</p>}
      <ul className="card mb-4 divide-y divide-border">
        {habits.data.length === 0 && editing !== "new" && (
          <li className="p-4 text-sm text-muted">No habits yet. Add the first one below.</li>
        )}
        {habits.data.map((h) =>
          editing === h.id ? (
            <li key={h.id}>
              <HabitForm habit={h} today={today} onDone={() => setEditing(null)} />
            </li>
          ) : (
            <li key={h.id} className="flex items-center gap-3 p-3">
              <span aria-hidden="true" className="size-3 shrink-0 rounded-full" style={{ background: areaById.get(h.areaId ?? "")?.color ?? "var(--border)" }} />
              <div className="min-w-0 flex-1">
                <p className="font-medium">{h.title}</p>
                <p className="truncate text-sm text-muted">
                  {describeSchedule(h.currentSchedule, settings.data?.workDays ?? "None")}
                  {h.kind === "Timed" && ` · ${h.targetMinutes} min`}
                  {h.reminderTime && ` · reminder ${h.reminderTime.slice(0, 5)}`}
                  {h.areaId && areaById.get(h.areaId) && ` · ${areaById.get(h.areaId)!.name}`}
                </p>
              </div>
              <button type="button" className="btn-ghost" onClick={() => setEditing(h.id)}>Edit</button>
              <button
                type="button"
                className="btn-ghost text-muted"
                disabled={save.isPending}
                onClick={() => {
                  setError(null);
                  save.mutateAsync({ id: h.id, habit: habitInput(h, { isArchived: true }) }).catch((e) => setError(errorMessage(e)));
                }}
              >
                Archive
              </button>
            </li>
          ),
        )}
        {editing === "new" && (
          <li>
            <HabitForm today={today} onDone={() => setEditing(null)} />
          </li>
        )}
      </ul>
      {editing !== "new" && (
        <button type="button" className="btn-primary" onClick={() => setEditing("new")}>
          + New habit
        </button>
      )}
    </>
  );
}

function AreasPanel() {
  const areas = useAreas();
  const save = useSaveArea();
  const del = useDeleteArea();
  const [name, setName] = useState("");
  const [color, setColor] = useState("#2f7a5f");
  const [error, setError] = useState<string | null>(null);

  if (!areas.data) return <LoadState isPending={areas.isPending} error={areas.error} />;
  const active = areas.data.filter((a) => !a.isArchived);
  const run = (p: Promise<unknown>) => {
    setError(null);
    return p.catch((e) => setError(errorMessage(e)));
  };

  return (
    <>
      <p className="mb-3 text-sm text-muted">Areas group habits, tasks and focus time, like projects or subjects.</p>
      {error && <p role="alert" className="mb-3 text-sm text-danger">{error}</p>}
      <ul className="card mb-4 divide-y divide-border">
        {active.length === 0 && <li className="p-4 text-sm text-muted">No areas yet.</li>}
        {active.map((a) => (
          <AreaRow key={a.id} area={a} onSave={(v) => run(save.mutateAsync(v))} onDelete={() => run(del.mutateAsync(a.id))} />
        ))}
      </ul>
      <form
        className="card flex flex-wrap items-end gap-2 p-3"
        onSubmit={(e) => {
          e.preventDefault();
          if (!name.trim()) return;
          run(save.mutateAsync({ name: name.trim(), color, isArchived: false }).then(() => setName("")));
        }}
      >
        <div className="min-w-40 flex-1">
          <label htmlFor="area-name" className="label">New area</label>
          <input id="area-name" className="input" value={name} maxLength={100} onChange={(e) => setName(e.target.value)} placeholder="Study" />
        </div>
        <div>
          <label htmlFor="area-color" className="label">Color</label>
          <input id="area-color" type="color" className="input w-14 p-1" value={color} onChange={(e) => setColor(e.target.value)} />
        </div>
        <button type="submit" className="btn-primary" disabled={save.isPending || !name.trim()}>Add</button>
      </form>
    </>
  );
}

function AreaRow({
  area,
  onSave,
  onDelete,
}: {
  area: Area;
  onSave: (v: { id: string; name: string; color: string; isArchived: boolean }) => void;
  onDelete: () => void;
}) {
  const [name, setName] = useState(area.name);
  const [color, setColor] = useState(area.color);
  const dirty = name.trim() !== area.name || color !== area.color;

  return (
    <li className="flex flex-wrap items-center gap-2 p-3">
      <label htmlFor={`c-${area.id}`} className="sr-only">Color for {area.name}</label>
      <input id={`c-${area.id}`} type="color" className="input w-12 p-1" value={color} onChange={(e) => setColor(e.target.value)} />
      <label htmlFor={`n-${area.id}`} className="sr-only">Name</label>
      <input id={`n-${area.id}`} className="input min-w-32 flex-1" value={name} maxLength={100} onChange={(e) => setName(e.target.value)} />
      {dirty && <button type="button" className="btn-primary" onClick={() => onSave({ id: area.id, name: name.trim(), color, isArchived: false })}>Save</button>}
      <button type="button" className="btn-ghost text-muted" onClick={() => onSave({ id: area.id, name: area.name, color: area.color, isArchived: true })}>Archive</button>
      <button
        type="button"
        className="btn-ghost text-danger"
        onClick={() => {
          if (confirm(`Delete "${area.name}"? Habits and tasks keep their history but lose this area.`)) onDelete();
        }}
      >
        Delete
      </button>
    </li>
  );
}

function ArchivedPanel() {
  const habits = useHabits(true);
  const areas = useAreas();
  const saveHabit = useSaveHabit();
  const delHabit = useDeleteHabit();
  const saveArea = useSaveArea();
  const [error, setError] = useState<string | null>(null);

  if (!habits.data || !areas.data) return <LoadState isPending={habits.isPending || areas.isPending} error={habits.error ?? areas.error} />;
  const archivedHabits = habits.data.filter((h) => h.isArchived);
  const archivedAreas = areas.data.filter((a) => a.isArchived);
  const run = (p: Promise<unknown>) => {
    setError(null);
    p.catch((e) => setError(errorMessage(e)));
  };

  return (
    <>
      {error && <p role="alert" className="mb-3 text-sm text-danger">{error}</p>}
      <Section title="Habits">
        <ul className="card divide-y divide-border">
          {archivedHabits.length === 0 && <li className="p-4 text-sm text-muted">No archived habits. Their history stays in your stats.</li>}
          {archivedHabits.map((h) => (
            <li key={h.id} className="flex items-center gap-3 p-3">
              <p className="min-w-0 flex-1 font-medium">{h.title}</p>
              <button type="button" className="btn-outline" onClick={() => run(saveHabit.mutateAsync({ id: h.id, habit: habitInput(h, { isArchived: false }) }))}>
                Restore
              </button>
              <button
                type="button"
                className="btn-ghost text-danger"
                onClick={() => {
                  if (confirm(`Delete "${h.title}" and all its history? This can't be undone. Archiving keeps the history.`)) run(delHabit.mutateAsync(h.id));
                }}
              >
                Delete
              </button>
            </li>
          ))}
        </ul>
      </Section>
      <Section title="Areas">
        <ul className="card divide-y divide-border">
          {archivedAreas.length === 0 && <li className="p-4 text-sm text-muted">No archived areas.</li>}
          {archivedAreas.map((a) => (
            <li key={a.id} className="flex items-center gap-3 p-3">
              <span aria-hidden="true" className="size-3 rounded-full" style={{ background: a.color }} />
              <p className="min-w-0 flex-1 font-medium">{a.name}</p>
              <button type="button" className="btn-outline" onClick={() => run(saveArea.mutateAsync({ id: a.id, name: a.name, color: a.color, isArchived: false }))}>
                Restore
              </button>
            </li>
          ))}
        </ul>
      </Section>
    </>
  );
}
