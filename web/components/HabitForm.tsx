"use client";

import { useState } from "react";
import { errorMessage } from "@/lib/api";
import { useAreas, useSaveHabit, useSettings } from "@/lib/queries";
import { formatWeekDays, orderedDays, parseWeekDays, shortDay } from "@/lib/schedule";
import type { DayName, Habit, HabitKind, IsoDate, ScheduleType } from "@/lib/types";

const SCHEDULE_TYPES: { value: ScheduleType; label: string }[] = [
  { value: "Daily", label: "Every day" },
  { value: "Weekdays", label: "Work days" },
  { value: "SpecificDays", label: "Specific days" },
  { value: "TimesPerWeek", label: "X times a week" },
];

/** "HH:mm" from the time input → "HH:mm:00" for the API's TimeOnly. */
const toApiTime = (t: string) => (t ? (t.length === 5 ? `${t}:00` : t) : null);

export function HabitForm({ habit, today, onDone }: { habit?: Habit; today: IsoDate; onDone: () => void }) {
  const areas = useAreas();
  const settings = useSettings();
  const save = useSaveHabit();
  const s = habit?.currentSchedule;

  const [title, setTitle] = useState(habit?.title ?? "");
  const [goal, setGoal] = useState(habit?.goal ?? "");
  const [kind, setKind] = useState<HabitKind>(habit?.kind ?? "Check");
  const [target, setTarget] = useState(habit?.targetMinutes?.toString() ?? "");
  const [areaId, setAreaId] = useState(habit?.areaId ?? "");
  const [reminder, setReminder] = useState(habit?.reminderTime?.slice(0, 5) ?? "");
  const [type, setType] = useState<ScheduleType>(s?.type ?? "Daily");
  const [days, setDays] = useState<DayName[]>(parseWeekDays(s?.days));
  const [times, setTimes] = useState(s?.timesPerWeek?.toString() ?? "3");
  const [effectiveFrom, setEffectiveFrom] = useState<IsoDate>(today);
  const [error, setError] = useState<string | null>(null);

  const scheduleChanged =
    !habit ||
    type !== s?.type ||
    (type === "SpecificDays" && formatWeekDays(days) !== (s?.days ?? "None")) ||
    (type === "TimesPerWeek" && Number(times) !== s?.timesPerWeek);

  function toggleDay(d: DayName) {
    setDays((cur) => (cur.includes(d) ? cur.filter((x) => x !== d) : [...cur, d]));
  }

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      await save.mutateAsync({
        id: habit?.id,
        habit: {
          title: title.trim(),
          goal: goal.trim() || null,
          kind,
          targetMinutes: kind === "Timed" ? Number(target) || null : null,
          areaId: areaId || null,
          reminderTime: toApiTime(reminder),
          sortOrder: habit?.sortOrder ?? 0,
          isArchived: habit?.isArchived ?? false,
        },
        schedule: scheduleChanged
          ? {
              effectiveFrom: habit ? effectiveFrom : null,
              type,
              days: type === "SpecificDays" ? formatWeekDays(days) : "None",
              timesPerWeek: type === "TimesPerWeek" ? Number(times) : null,
            }
          : undefined,
      });
      onDone();
    } catch (err) {
      setError(errorMessage(err));
    }
  }

  const idp = habit?.id ?? "new";
  const weekStartsOn = settings.data?.weekStartsOn ?? "Monday";

  return (
    <form onSubmit={submit} className="space-y-4 p-4" aria-label={habit ? `Edit ${habit.title}` : "New habit"}>
      <div>
        <label htmlFor={`${idp}-title`} className="label">Habit</label>
        <input id={`${idp}-title`} className="input" required maxLength={200} value={title} onChange={(e) => setTitle(e.target.value)} placeholder="Read" />
      </div>
      <div>
        <label htmlFor={`${idp}-goal`} className="label">Goal <span className="font-normal text-muted">(optional)</span></label>
        <input id={`${idp}-goal`} className="input" maxLength={500} value={goal} onChange={(e) => setGoal(e.target.value)} placeholder="Read for 10 minutes" />
      </div>

      <fieldset>
        <legend className="label">Kind</legend>
        <div className="flex flex-wrap gap-2">
          {(["Check", "Timed"] as HabitKind[]).map((k) => (
            <label key={k} className="btn-outline cursor-pointer has-[:checked]:border-accent has-[:checked]:bg-accent-soft">
              <input type="radio" name={`${idp}-kind`} value={k} checked={kind === k} onChange={() => setKind(k)} className="sr-only" />
              {k === "Check" ? "Check off" : "Timed"}
            </label>
          ))}
          {kind === "Timed" && (
            <div className="flex items-center gap-2">
              <label htmlFor={`${idp}-target`} className="sr-only">Target minutes</label>
              <input id={`${idp}-target`} type="number" min={1} max={1440} required className="input w-24" value={target} onChange={(e) => setTarget(e.target.value)} />
              <span className="text-sm text-muted">min a day</span>
            </div>
          )}
        </div>
      </fieldset>

      <fieldset>
        <legend className="label">Schedule</legend>
        <div className="flex flex-wrap gap-2">
          {SCHEDULE_TYPES.map((t) => (
            <label key={t.value} className="btn-outline cursor-pointer has-[:checked]:border-accent has-[:checked]:bg-accent-soft">
              <input type="radio" name={`${idp}-type`} value={t.value} checked={type === t.value} onChange={() => setType(t.value)} className="sr-only" />
              {t.label}
            </label>
          ))}
        </div>
        {type === "SpecificDays" && (
          <div className="mt-2 flex flex-wrap gap-1.5" role="group" aria-label="Days">
            {orderedDays(weekStartsOn).map((d) => (
              <button key={d} type="button" aria-pressed={days.includes(d)} onClick={() => toggleDay(d)} className="btn-outline min-w-12 px-2 aria-pressed:border-accent aria-pressed:bg-accent aria-pressed:text-accent-fg">
                {shortDay(d)}
              </button>
            ))}
          </div>
        )}
        {type === "TimesPerWeek" && (
          <div className="mt-2 flex items-center gap-2">
            <label htmlFor={`${idp}-times`} className="sr-only">Times per week</label>
            <input id={`${idp}-times`} type="number" min={1} max={7} required className="input w-20" value={times} onChange={(e) => setTimes(e.target.value)} />
            <span className="text-sm text-muted">times a week, any days</span>
          </div>
        )}
        {habit && scheduleChanged && (
          <div className="mt-3 rounded-xl bg-surface-2 p-3 text-sm">
            <label htmlFor={`${idp}-from`} className="label">New schedule starts on</label>
            <input id={`${idp}-from`} type="date" className="input w-auto" value={effectiveFrom} onChange={(e) => setEffectiveFrom(e.target.value)} required />
            <p className="mt-1 text-muted">Earlier days keep the old schedule, so past stats stay the same.</p>
          </div>
        )}
      </fieldset>

      <div className="grid gap-4 sm:grid-cols-2">
        <div>
          <label htmlFor={`${idp}-area`} className="label">Area <span className="font-normal text-muted">(optional)</span></label>
          <select id={`${idp}-area`} className="input" value={areaId} onChange={(e) => setAreaId(e.target.value)}>
            <option value="">None</option>
            {areas.data?.filter((a) => !a.isArchived || a.id === areaId).map((a) => (
              <option key={a.id} value={a.id}>{a.name}</option>
            ))}
          </select>
        </div>
        <div>
          <label htmlFor={`${idp}-reminder`} className="label">Reminder <span className="font-normal text-muted">(optional)</span></label>
          <input id={`${idp}-reminder`} type="time" className="input" value={reminder} onChange={(e) => setReminder(e.target.value)} />
        </div>
      </div>

      {error && <p role="alert" className="text-sm text-danger">{error}</p>}
      <div className="flex gap-2">
        <button type="submit" className="btn-primary" disabled={save.isPending}>{save.isPending ? "Saving…" : habit ? "Save changes" : "Add habit"}</button>
        <button type="button" className="btn-ghost" onClick={onDone}>Cancel</button>
      </div>
    </form>
  );
}
