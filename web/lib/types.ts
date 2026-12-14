// Mirrors the API DTOs (HabitTracker.Application/Dtos.cs). Dates are "YYYY-MM-DD", times "HH:mm:ss".

export type IsoDate = string;
export type DayName = "Sunday" | "Monday" | "Tuesday" | "Wednesday" | "Thursday" | "Friday" | "Saturday";

export type HabitKind = "Check" | "Timed";
export type ScheduleType = "Daily" | "Weekdays" | "SpecificDays" | "TimesPerWeek";
export type EntryStatus = "Done" | "Skipped";
export type EntrySource = "Manual" | "FocusSession";
export type TaskState = "Open" | "Done";

/** Flags enum serialized by name: "None", "All", or "Monday, Friday". */
export type WeekDaysValue = string;

export interface Area {
  id: string;
  name: string;
  color: string;
  isArchived: boolean;
}

export interface Schedule {
  id: string;
  effectiveFrom: IsoDate;
  type: ScheduleType;
  days: WeekDaysValue;
  timesPerWeek: number | null;
}

export interface Habit {
  id: string;
  title: string;
  goal: string | null;
  kind: HabitKind;
  targetMinutes: number | null;
  areaId: string | null;
  reminderTime: string | null;
  isArchived: boolean;
  sortOrder: number;
  currentSchedule: Schedule | null;
}

export interface Entry {
  habitId: string;
  localDate: IsoDate;
  status: EntryStatus;
  source: EntrySource;
  note: string | null;
}

export interface Task {
  id: string;
  title: string;
  localDate: IsoDate | null;
  areaId: string | null;
  estimatedMinutes: number | null;
  status: TaskState;
  completedAt: string | null;
  note: string | null;
  sortOrder: number;
}

export interface Totals {
  planned: number;
  done: number;
  bonus: number;
}

export interface DayHabit {
  habit: Habit;
  isPlanned: boolean;
  entry: Entry | null;
  /** Focus minutes linked to this habit on the day (running sessions included). */
  focusMinutes: number;
}

export type SessionState = "Running" | "Paused" | "Finished";

/** UTC instants end in "Z"; *Local fields are the user's wall time with no zone (for display only). */
export interface Session {
  id: string;
  state: SessionState;
  localDate: IsoDate;
  startedAt: string;
  endedAt: string | null;
  startedAtLocal: string;
  endedAtLocal: string | null;
  closedSeconds: number;
  openSegmentStartedAt: string | null;
  durationSeconds: number;
  habitId: string | null;
  taskId: string | null;
  areaId: string | null;
  label: string | null;
  note: string | null;
  isManual: boolean;
  serverNow: string;
}

export interface SessionLinks {
  habitId: string | null;
  taskId: string | null;
  areaId: string | null;
}

export interface SessionInput extends SessionLinks {
  /** Local wall time "YYYY-MM-DDTHH:mm:ss" in the user's time zone. */
  startLocal: string;
  endLocal: string;
  note: string | null;
}

export interface WeeklyHabit {
  habit: Habit;
  done: number;
  target: number;
  /** Entry on the requested day (Day view only). */
  entry: Entry | null;
}

export interface Day {
  date: IsoDate;
  today: IsoDate;
  habits: DayHabit[];
  weekly: WeeklyHabit[];
  tasks: Task[];
  stillOpenFromEarlier: Task[];
  totals: Totals;
  sessions: Session[];
  focusMinutes: number;
}

export interface WeekDay {
  date: IsoDate;
  totals: Totals;
  tasks: Task[];
}

export interface Week {
  start: IsoDate;
  days: WeekDay[];
  weekly: WeeklyHabit[];
  totals: Totals;
}

export interface Settings {
  timeZone: string;
  dayStartsAt: string;
  weekStartsOn: DayName;
  workDays: WeekDaysValue;
  quietHoursStart: string | null;
  quietHoursEnd: string | null;
  planningNudgeAt: string | null;
  dailyReviewAt: string | null;
  forgottenTimerHours: number;
  notifyHabitReminders: boolean;
  notifyPlanningNudge: boolean;
  notifyDailyReview: boolean;
  notifyForgottenTimer: boolean;
  notifyWeeklySummary: boolean;
}

export interface HabitInput {
  title: string;
  goal: string | null;
  kind: HabitKind;
  targetMinutes: number | null;
  areaId: string | null;
  reminderTime: string | null;
  sortOrder: number;
  isArchived: boolean;
}

export interface ScheduleInput {
  effectiveFrom: IsoDate | null;
  type: ScheduleType;
  days: WeekDaysValue;
  timesPerWeek: number | null;
}

export interface TaskInput {
  title: string;
  localDate: IsoDate | null;
  areaId: string | null;
  estimatedMinutes: number | null;
  status: TaskState;
  note: string | null;
  sortOrder: number;
}

export type FocusGroupBy = "Habit" | "Task" | "Area";

export interface FocusGroup {
  key: string;
  label: string;
  color: string | null;
  minutes: number;
}

export interface Summary {
  from: IsoDate;
  to: IsoDate;
  totals: Totals;
  habitTotals: Totals;
  focusMinutes: number;
  groupBy: FocusGroupBy;
  groups: FocusGroup[];
}

export interface TrendDay {
  date: IsoDate;
  totals: Totals;
  habitTotals: Totals;
  focusMinutes: number;
}

export interface Rate {
  days: number;
  planned: number;
  done: number;
}

export interface Trends {
  today: IsoDate;
  days: TrendDay[];
  last7: Rate;
  last30: Rate;
}

export interface HabitStanding {
  habitId: string;
  title: string;
  areaId: string | null;
  areaColor: string | null;
  isFlexible: boolean;
  planned: number;
  done: number;
  rate: number | null;
  currentStreak: number;
  focusMinutes: number;
}

export interface HabitStandings {
  from: IsoDate;
  to: IsoDate;
  rangeDays: number;
  habits: HabitStanding[];
}

export interface InboxItem {
  id: string;
  title: string;
  body: string;
  url: string;
  createdAt: string;
  isRead: boolean;
}

export interface Inbox {
  unread: number;
  items: InboxItem[];
}

export interface Me {
  id: string;
  email: string;
  /** The server has the login screen switched off ("Auth:Disabled"). */
  autoLogin: boolean;
}

