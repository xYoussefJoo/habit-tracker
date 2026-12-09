"use client";

import { useState } from "react";
import { addDays, DAY_NAMES, dayOfWeek, formatDay, weekStart as weekStartOf } from "@/lib/dates";
import { calendarLevel, dayLabel, percent, rateMessage, type CalendarLevel } from "@/lib/insights";
import { useSettings, useSummary, useTrends } from "@/lib/queries";
import { orderedDays, shortDay } from "@/lib/schedule";
import { formatMinutes } from "@/lib/timer";
import type { DayName, FocusGroup, FocusGroupBy, IsoDate, Rate, TrendDay } from "@/lib/types";
import { LoadState, PageHeader, Section } from "./ui";

type RangeKey = "week" | "30d";

export function InsightsView() {
  const trends = useTrends(30);
  const settings = useSettings();
  const [range, setRange] = useState<RangeKey>("week");
  const [groupBy, setGroupBy] = useState<FocusGroupBy>("Habit");

  if (!trends.data || !settings.data) {
    return (
      <>
        <PageHeader title="Insights" />
        <LoadState isPending={trends.isPending || settings.isPending} error={trends.error ?? settings.error} />
      </>
    );
  }

  const t = trends.data;
  const weekStartsOn = settings.data.weekStartsOn;
  const from = range === "week" ? weekStartOf(t.today, weekStartsOn) : addDays(t.today, -29);
  const to = range === "week" ? addDays(from, 6) : t.today;
  const todayStat = t.days.find((d) => d.date === t.today);

  return (
    <>
      <PageHeader title="Insights" />

      {/* Filters: one row above the charts */}
      <div className="mb-5 flex flex-wrap items-center gap-3">
        <Segmented
          label="Range"
          value={range}
          onChange={setRange}
          options={[
            { value: "week", label: "This week" },
            { value: "30d", label: "Last 30 days" },
          ]}
        />
        <Segmented
          label="Group focus by"
          value={groupBy}
          onChange={setGroupBy}
          options={[
            { value: "Habit", label: "Habit" },
            { value: "Task", label: "Task" },
            { value: "Area", label: "Area" },
          ]}
        />
      </div>

      <div className="mb-6 grid gap-3 sm:grid-cols-2">
        {todayStat && <TodayTile day={todayStat} />}
        <RangeTile from={from} to={to} groupBy={groupBy} label={range === "week" ? "This week" : "Last 30 days"} />
        <RateTile rate={t.last7} title="Last 7 days" unit="week" />
        <RateTile rate={t.last30} title="Last 30 days" unit="month" />
      </div>

      <FocusBreakdown from={from} to={to} groupBy={groupBy} />

      <DailyFocus days={daysInRange(t.days, from, to)} today={t.today} />

      <ConsistencyCalendar days={t.days} today={t.today} weekStartsOn={weekStartsOn} />
    </>
  );
}

/** Every date in the range, so the week chart always has 7 slots (days after today are empty). */
function daysInRange(days: TrendDay[], from: IsoDate, to: IsoDate): TrendDay[] {
  const byDate = new Map(days.map((d) => [d.date, d]));
  const empty = { planned: 0, done: 0, bonus: 0 };
  const out: TrendDay[] = [];
  for (let d = from; d <= to; d = addDays(d, 1)) out.push(byDate.get(d) ?? { date: d, totals: empty, habitTotals: empty, focusMinutes: 0 });
  return out;
}

// ---------- Filters ----------

function Segmented<T extends string>({
  label,
  value,
  onChange,
  options,
}: {
  label: string;
  value: T;
  onChange: (v: T) => void;
  options: { value: T; label: string }[];
}) {
  return (
    <div role="radiogroup" aria-label={label} className="inline-flex rounded-xl bg-surface-2 p-1">
      {options.map((o) => (
        <button
          key={o.value}
          type="button"
          role="radio"
          aria-checked={value === o.value}
          onClick={() => onChange(o.value)}
          className="rounded-lg px-3 py-1.5 text-sm text-muted aria-checked:bg-surface aria-checked:font-semibold aria-checked:text-text aria-checked:shadow-sm"
        >
          {o.label}
        </button>
      ))}
    </div>
  );
}

// ---------- Stat tiles (single numbers are tiles, not charts) ----------

function Tile({ title, value, sub }: { title: string; value: string; sub: string }) {
  return (
    <section className="card p-4" aria-label={title}>
      <h2 className="section-label">{title}</h2>
      <p className="display mt-2 text-3xl font-semibold tabular-nums text-accent">{value}</p>
      <p className="mt-1 text-sm text-muted">{sub}</p>
    </section>
  );
}

function TodayTile({ day }: { day: TrendDay }) {
  const h = day.habitTotals;
  return (
    <Tile
      title="Today"
      value={h.planned ? `${h.done} of ${h.planned} habits` : "No habits planned"}
      sub={`${formatMinutes(day.focusMinutes * 60)} of focus${h.bonus ? ` · +${h.bonus} bonus` : ""}`}
    />
  );
}

function RangeTile({ from, to, groupBy, label }: { from: IsoDate; to: IsoDate; groupBy: FocusGroupBy; label: string }) {
  const summary = useSummary(from, to, groupBy);
  const s = summary.data;
  return (
    <Tile
      title={label}
      value={s ? (s.habitTotals.planned ? `${s.habitTotals.done} of ${s.habitTotals.planned} habits` : "No habits planned") : "…"}
      sub={s ? `${formatMinutes(s.focusMinutes * 60)} of focus · ${s.totals.done} of ${s.totals.planned} habits + tasks` : "Loading…"}
    />
  );
}

function RateTile({ rate, title, unit }: { rate: Rate; title: string; unit: "week" | "month" }) {
  const pct = percent(rate.done, rate.planned);
  return <Tile title={`${title} (complete days)`} value={pct === null ? "–" : `${pct}%`} sub={rateMessage(rate, unit)} />;
}

// ---------- Focus by habit / task / area: one-hue horizontal bars ----------

function FocusBreakdown({ from, to, groupBy }: { from: IsoDate; to: IsoDate; groupBy: FocusGroupBy }) {
  const summary = useSummary(from, to, groupBy);
  const groups = summary.data?.groups ?? [];
  const max = Math.max(1, ...groups.map((g) => g.minutes));

  return (
    <Section title={`Focus by ${groupBy.toLowerCase()}`}>
      <div className="card p-4">
        {summary.isPending ? (
          <LoadState isPending error={null} />
        ) : groups.length === 0 ? (
          <p className="text-sm text-muted">No focus time in this range yet. A short session is a great start.</p>
        ) : (
          <ul className="space-y-3">
            {groups.map((g) => (
              <BarRow key={g.key} group={g} max={max} groupBy={groupBy} />
            ))}
          </ul>
        )}
      </div>
    </Section>
  );
}

function BarRow({ group, max, groupBy }: { group: FocusGroup; max: number; groupBy: FocusGroupBy }) {
  return (
    <li className="grid grid-cols-[minmax(0,9rem)_1fr_auto] items-center gap-3 sm:grid-cols-[minmax(0,12rem)_1fr_auto]">
      <span className="flex min-w-0 items-center gap-2 text-sm">
        {/* An area's own color identifies it next to the label; the bar itself stays one hue (magnitude). */}
        {groupBy === "Area" && group.color && <span aria-hidden="true" className="size-2.5 shrink-0 rounded-full" style={{ background: group.color }} />}
        <span className="truncate">{group.label}</span>
      </span>
      <span className="h-3 rounded-r-[4px] bg-transparent" aria-hidden="true">
        <span
          className="block h-full rounded-r-[4px] bg-accent"
          style={{ width: `${Math.max(2, (group.minutes / max) * 100)}%` }}
          title={`${group.label}: ${formatMinutes(group.minutes * 60)}`}
        />
      </span>
      <span className="text-sm tabular-nums text-muted">{formatMinutes(group.minutes * 60)}</span>
    </li>
  );
}

// ---------- Focus per day: one-hue column chart with hover tooltip + table view ----------

function DailyFocus({ days, today }: { days: TrendDay[]; today: IsoDate }) {
  const [hover, setHover] = useState<number | null>(null);
  const [asTable, setAsTable] = useState(false);
  const max = Math.max(30, ...days.map((d) => d.focusMinutes));
  const dense = days.length > 10;

  return (
    <Section
      title="Focus per day"
      aside={
        <button type="button" className="text-sm text-muted underline-offset-2 hover:underline" onClick={() => setAsTable((v) => !v)}>
          {asTable ? "Show chart" : "Show table"}
        </button>
      }
    >
      <div className="card p-4">
        {asTable ? (
          <DataTable
            caption="Focus minutes per day"
            head={["Day", "Focus", "Habits done"]}
            rows={days.map((d) => [formatDay(d.date), formatMinutes(d.focusMinutes * 60), dayLabel(d.habitTotals)])}
          />
        ) : (
          <div className="relative">
            <div className="flex h-36 items-end gap-[2px] border-b border-border" role="list" aria-label="Focus minutes per day">
              {days.map((d, i) => (
                <div
                  key={d.date}
                  role="listitem"
                  tabIndex={0}
                  aria-label={`${formatDay(d.date)}: ${formatMinutes(d.focusMinutes * 60)}`}
                  onMouseEnter={() => setHover(i)}
                  onMouseLeave={() => setHover(null)}
                  onFocus={() => setHover(i)}
                  onBlur={() => setHover(null)}
                  // Hit target is the full column height, bigger than the bar.
                  className="flex h-full flex-1 cursor-default items-end justify-center"
                >
                  <div
                    className={`w-full max-w-8 rounded-t-[4px] ${d.date === today ? "bg-accent" : "bg-seq-3"} ${hover === i ? "opacity-80" : ""}`}
                    style={{ height: d.focusMinutes ? `${Math.max(3, (d.focusMinutes / max) * 100)}%` : "0" }}
                  />
                </div>
              ))}
            </div>
            <div className="mt-1 flex gap-[2px]" aria-hidden="true">
              {days.map((d, i) => (
                <span key={d.date} className="flex-1 text-center text-[10px] text-muted">
                  {!dense || i % 5 === 0 || d.date === today ? (dense ? d.date.slice(8) : shortDay(DAY_NAMES[dayOfWeek(d.date)])) : ""}
                </span>
              ))}
            </div>
            {hover !== null && days[hover] && (
              <div
                role="tooltip"
                className="card pointer-events-none absolute -top-2 z-10 -translate-x-1/2 -translate-y-full px-3 py-2 text-xs shadow-lg"
                style={{ left: `${((hover + 0.5) / days.length) * 100}%` }}
              >
                <p className="font-semibold">{formatDay(days[hover].date)}</p>
                <p className="text-muted">{formatMinutes(days[hover].focusMinutes * 60)} of focus</p>
              </div>
            )}
          </div>
        )}
      </div>
    </Section>
  );
}

// ---------- Consistency calendar: sequential one-hue ramp, legend, tooltip, table view ----------

const LEVEL_CLASS: Record<Exclude<CalendarLevel, "none">, string> = {
  0: "bg-surface-2",
  1: "bg-seq-1",
  2: "bg-seq-2",
  3: "bg-seq-3",
  4: "bg-seq-4",
};

function Cell({ level, className = "" }: { level: CalendarLevel; className?: string }) {
  return level === "none" ? (
    <span className={`block rounded-[4px] border border-dashed border-border ${className}`} />
  ) : (
    <span className={`block rounded-[4px] ${LEVEL_CLASS[level]} ${className}`} />
  );
}

function ConsistencyCalendar({ days, today, weekStartsOn }: { days: TrendDay[]; today: IsoDate; weekStartsOn: DayName }) {
  const [hover, setHover] = useState<number | null>(null);
  const [asTable, setAsTable] = useState(false);
  const first = days[0]?.date;
  const lead = first ? (dayOfWeek(first) - DAY_NAMES.indexOf(weekStartsOn) + 7) % 7 : 0;

  return (
    <Section
      title="Consistency, last 30 days"
      aside={
        <button type="button" className="text-sm text-muted underline-offset-2 hover:underline" onClick={() => setAsTable((v) => !v)}>
          {asTable ? "Show calendar" : "Show table"}
        </button>
      }
    >
      <div className="card p-4">
        {asTable ? (
          <DataTable
            caption="Habits and tasks done per day"
            head={["Day", "Done"]}
            rows={[...days].reverse().map((d) => [formatDay(d.date), dayLabel(d.totals)])}
          />
        ) : (
          <>
            <div className="relative mx-auto max-w-sm">
              <div className="mb-1 grid grid-cols-7 gap-[2px]" aria-hidden="true">
                {orderedDays(weekStartsOn).map((d) => (
                  <span key={d} className="text-center text-[10px] text-muted">{shortDay(d).slice(0, 2)}</span>
                ))}
              </div>
              <div className="grid grid-cols-7 gap-[2px]" role="list" aria-label="Daily consistency">
                {Array.from({ length: lead }, (_, i) => (
                  <span key={`lead-${i}`} aria-hidden="true" />
                ))}
                {days.map((d, i) => (
                  <div
                    key={d.date}
                    role="listitem"
                    tabIndex={0}
                    aria-label={`${formatDay(d.date, "long")}: ${dayLabel(d.totals)}`}
                    onMouseEnter={() => setHover(i)}
                    onMouseLeave={() => setHover(null)}
                    onFocus={() => setHover(i)}
                    onBlur={() => setHover(null)}
                    className={`aspect-square rounded-[5px] p-[1px] ${d.date === today ? "ring-2 ring-accent ring-offset-1 ring-offset-surface" : ""}`}
                  >
                    <Cell level={calendarLevel(d.totals)} className="size-full" />
                  </div>
                ))}
              </div>
              {hover !== null && days[hover] && (
                <div role="tooltip" className="card pointer-events-none absolute left-1/2 top-0 z-10 -translate-x-1/2 -translate-y-full px-3 py-2 text-xs shadow-lg">
                  <p className="font-semibold">{formatDay(days[hover].date, "long")}</p>
                  <p className="text-muted">{dayLabel(days[hover].totals)}</p>
                </div>
              )}
            </div>
            {/* Legend: color is never the only signal — every cell also has a label and a table view. */}
            <div className="mt-4 flex flex-wrap items-center justify-center gap-x-4 gap-y-2 text-xs text-muted">
              <span className="flex items-center gap-1.5"><Cell level="none" className="size-3" />Nothing planned</span>
              <span className="flex items-center gap-1.5">
                Less
                {([0, 1, 2, 3, 4] as const).map((l) => <Cell key={l} level={l} className="size-3" />)}
                More done
              </span>
            </div>
          </>
        )}
      </div>
    </Section>
  );
}

function DataTable({ caption, head, rows }: { caption: string; head: string[]; rows: string[][] }) {
  return (
    <div className="max-h-80 overflow-auto">
      <table className="w-full text-left text-sm">
        <caption className="sr-only">{caption}</caption>
        <thead className="sticky top-0 bg-surface text-muted">
          <tr>{head.map((h) => <th key={h} scope="col" className="py-1.5 pr-4 font-medium">{h}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-border">
          {rows.map((r) => (
            <tr key={r[0]}>{r.map((c, i) => (i === 0 ? <th key={i} scope="row" className="py-1.5 pr-4 font-normal">{c}</th> : <td key={i} className="py-1.5 pr-4 tabular-nums">{c}</td>))}</tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

