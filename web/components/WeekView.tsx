"use client";

import {
  DndContext,
  KeyboardSensor,
  PointerSensor,
  TouchSensor,
  useDraggable,
  useDroppable,
  useSensor,
  useSensors,
  type DragEndEvent,
} from "@dnd-kit/core";
import Link from "next/link";
import { useState } from "react";
import { errorMessage } from "@/lib/api";
import { addDays, formatDay } from "@/lib/dates";
import { useDay, useSaveTask, useWeek } from "@/lib/queries";
import type { IsoDate, Task, WeekDay } from "@/lib/types";
import { LoadState, NavArrow, PageHeader, ProgressSummary, Section } from "./ui";

export function WeekView({ start }: { start: IsoDate | null }) {
  const week = useWeek(start);
  const today = useDay(null).data?.today; // the server decides "today" (time zone + day start)
  const save = useSaveTask();
  const [error, setError] = useState<string | null>(null);
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 6 } }),
    useSensor(TouchSensor, { activationConstraint: { delay: 200, tolerance: 6 } }),
    useSensor(KeyboardSensor),
  );

  if (!week.data) return <LoadState isPending={week.isPending} error={week.error} />;
  const w = week.data;
  const end = addDays(w.start, 6);
  const tasksById = new Map(w.days.flatMap((d) => d.tasks).map((t) => [t.id, t]));

  function onDragEnd(e: DragEndEvent) {
    const task = tasksById.get(String(e.active.id));
    const target = e.over?.id ? String(e.over.id) : null;
    if (!task || !target || task.localDate === target) return;
    setError(null);
    save
      .mutateAsync({
        id: task.id,
        input: {
          title: task.title,
          localDate: target,
          areaId: task.areaId,
          estimatedMinutes: task.estimatedMinutes,
          status: task.status,
          note: task.note,
          sortOrder: task.sortOrder,
        },
      })
      .catch((err) => setError(errorMessage(err)));
  }

  return (
    <>
      <PageHeader title={`${formatDay(w.start)} – ${formatDay(end)}`}>
        <div className="flex items-center gap-2">
          <NavArrow href={`/week?start=${addDays(w.start, -7)}`} dir="prev" label="Previous week" />
          {start && (
            <Link href="/week" className="btn-outline">
              This week
            </Link>
          )}
          <NavArrow href={`/week?start=${addDays(w.start, 7)}`} dir="next" label="Next week" />
        </div>
      </PageHeader>

      <ProgressSummary totals={w.totals} scope="week" />

      {w.weekly.length > 0 && (
        <Section title="Flexible habits">
          <ul className="card divide-y divide-border">
            {w.weekly.map((h) => (
              <li key={h.habit.id} className="flex items-center justify-between gap-3 p-3">
                <span className="font-medium">{h.habit.title}</span>
                <span className="text-sm text-muted">
                  {h.done} of {h.target}
                </span>
              </li>
            ))}
          </ul>
        </Section>
      )}

      {error && (
        <p role="alert" className="card mb-4 border-danger p-3 text-sm text-danger">
          {error}
        </p>
      )}

      <p className="mb-3 text-sm text-muted">Drag a task to another day to move it. Keyboard: focus a task, press Space, use arrows, press Space again.</p>

      <DndContext sensors={sensors} onDragEnd={onDragEnd}>
        <div className="grid gap-3 md:grid-cols-7 md:gap-2">
          {w.days.map((d) => (
            <DayColumn key={d.date} day={d} isToday={d.date === today} />
          ))}
        </div>
      </DndContext>
    </>
  );
}

function DayColumn({ day, isToday }: { day: WeekDay; isToday: boolean }) {
  const { setNodeRef, isOver } = useDroppable({ id: day.date });
  return (
    <div
      ref={setNodeRef}
      className={`card flex min-h-28 flex-col p-2 transition-colors ${isOver ? "border-accent bg-accent-soft" : ""} ${isToday ? "ring-2 ring-accent" : ""}`}
    >
      <Link href={`/day?date=${day.date}`} className="mb-2 block rounded-lg px-1 hover:bg-surface-2">
        <span className="block text-sm font-semibold">
          {formatDay(day.date)}
          {isToday && <span className="ml-1 text-xs font-medium text-accent">· today</span>}
        </span>
        <span className="text-xs text-muted">
          {day.totals.done}/{day.totals.planned} done
          {day.totals.bonus > 0 && ` · +${day.totals.bonus}`}
        </span>
      </Link>
      <ul className="flex flex-1 flex-col gap-1.5">
        {day.tasks.map((t) => (
          <DraggableTask key={t.id} task={t} />
        ))}
      </ul>
    </div>
  );
}

function DraggableTask({ task }: { task: Task }) {
  const { attributes, listeners, setNodeRef, transform, isDragging } = useDraggable({ id: task.id });
  const style = transform ? { transform: `translate3d(${transform.x}px, ${transform.y}px, 0)` } : undefined;
  const done = task.status === "Done";
  return (
    <li
      ref={setNodeRef}
      style={style}
      {...listeners}
      {...attributes}
      aria-roledescription="draggable task"
      aria-label={`${task.title}${done ? ", done" : ""}. Press space to move it to another day.`}
      className={`cursor-grab touch-none rounded-lg border border-border bg-surface-2 px-2 py-1.5 text-sm ${isDragging ? "z-10 opacity-80 shadow-lg" : ""} ${done ? "text-muted line-through" : ""}`}
    >
      {done && <span className="sr-only">Done: </span>}
      {task.title}
    </li>
  );
}
