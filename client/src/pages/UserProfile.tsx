import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { FileDown, FileSpreadsheet, Mail, Building2, UserCheck } from 'lucide-react';
import { api, download } from '../lib/api';
import { Card, Loading, Kpi, Avatar, Badge, Empty, Tabs, ErrorBox } from '../components/ui';
import DateFilter, { type Range } from '../components/DateFilter';
import { Bars, Lines } from '../components/charts';
import { fmtDate, fmtHours, fmtPct } from '../lib/format';

const mShort = (s: string) => new Date(`${s}-01T00:00:00Z`).toLocaleDateString('en-GB', { month: 'short', year: '2-digit', timeZone: 'UTC' });

export function EmployeePerformance({ userId }: { userId: number }) {
  const [range, setRange] = useState<Range>({ preset: 'month' });
  const [tab, setTab] = useState<'history' | 'tasks'>('history');
  const q = { preset: range.preset, from: range.from, to: range.to };
  const { data: r, isLoading, error } = useQuery<any>({ queryKey: ['emp-report', userId, range], queryFn: () => api.get(`/reports/employee/${userId}`, q) });
  const exp = (format: string) => toast.promise(download(`/reports/employee/${userId}`, { ...q, format }), { loading: 'Preparing…', success: 'Downloaded', error: (e) => e.message });
  if (error) return <ErrorBox error={error} />;
  if (isLoading || !r) return <Loading />;
  const m = r.metrics || {};
  return (
    <div>
      <div className="card mb-4 flex flex-col gap-4 p-5 md:flex-row md:items-center">
        <Avatar name={r.user.name} size="lg" />
        <div className="flex-1">
          <h1 className="text-xl font-semibold text-slate-900">{r.user.name} <span className="font-mono text-sm text-slate-400">{r.user.employeeId}</span></h1>
          <p className="mt-1 flex flex-wrap gap-x-4 gap-y-1 text-sm text-slate-500">
            <span className="flex items-center gap-1"><Building2 className="h-4 w-4" />{r.user.designation || '—'} · {r.user.department || '—'}</span>
            {r.user.manager && <span className="flex items-center gap-1"><UserCheck className="h-4 w-4" />Reports to {r.user.manager}</span>}
            {r.user.email && <span className="flex items-center gap-1"><Mail className="h-4 w-4" />{r.user.email}</span>}
          </p>
        </div>
        <div className="flex flex-wrap gap-2"><button className="btn-secondary" onClick={() => exp('pdf')}><FileDown className="h-4 w-4" />PDF</button><button className="btn-secondary" onClick={() => exp('xlsx')}><FileSpreadsheet className="h-4 w-4" />Excel</button></div>
      </div>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-2"><p className="text-sm text-slate-500">{fmtDate(r.from)} – {fmtDate(r.to)}</p><DateFilter value={range} onChange={setRange} /></div>
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-6">
        <Kpi label="Tasks assigned" value={m.assigned ?? 0} />
        <Kpi label="Completed" value={m.completed ?? 0} tone="green" />
        <Kpi label="Under review" value={m.underReview ?? 0} tone="cyan" />
        <Kpi label="Testing pending" value={m.testingPending ?? 0} tone="violet" hint="waiting for this person to test" />
        <Kpi label="Hosting pending" value={m.hostingPending ?? 0} tone="violet" hint="waiting for hosting" />
        <Kpi label="Pending" value={m.pending ?? 0} tone="amber" />
        <Kpi label="Overdue" value={m.overdue ?? 0} tone="red" />
        <Kpi label="Cancelled" value={m.cancelled ?? 0} tone="slate" />
        <Kpi label="Hours logged" value={fmtHours(m.hoursLogged ?? 0)} tone="cyan" />
        <Kpi label="On-time completion" value={fmtPct(m.onTimeRate)} tone="green" hint="completed on/before planned date" />
        <Kpi label="Task completion rate" value={fmtPct(m.completionRate)} tone="blue" hint="completed ÷ active in period" />
        <Kpi label="Schedule adherence" value={fmtPct(m.scheduleAdherence)} tone="violet" hint="tasks on schedule ÷ active" />
        <Kpi label="Avg completion time" value={m.avgCompletionDays != null ? `${m.avgCompletionDays} d` : '—'} tone="slate" />
        <Kpi label="Est. vs actual hours" value={`${fmtHours(m.estimatedHours)} / ${fmtHours(m.actualHours)}`} tone="brand" hint="completed tasks" />
        <Kpi label="Effort variance" value={m.effortVariancePct == null ? '—' : `${m.effortVariancePct > 0 ? '+' : ''}${Math.round(m.effortVariancePct)}%`} tone={m.effortVariancePct > 10 ? 'red' : 'green'} hint="(actual − estimated) ÷ estimated" />
      </div>
      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        <Card title="Monthly productivity trend"><Bars data={r.trend} x="month" xFormatter={mShort} rightAxis series={[{ key: 'completed', name: 'Completed', color: '#4f46e5' }, { key: 'hours', name: 'Hours', color: '#94a3b8' }, { key: 'onTimeRate', name: 'On-time %', type: 'line', color: '#10b981', yAxisId: 'r' }]} /></Card>
        <Card title="Daily activity in period"><Lines data={r.daily} x="date" series={[{ key: 'hours', name: 'Hours', color: '#06b6d4' }, { key: 'completed', name: 'Completed', color: '#10b981' }]} /></Card>
      </div>
      <Card className="mt-4" bodyClass="p-0">
        <div className="px-4 pt-2"><Tabs value={tab} onChange={setTab} tabs={[{ value: 'history', label: 'Daily work history', count: r.history.length }, { value: 'tasks', label: 'Tasks', count: r.tasks.length }]} /></div>
        {tab === 'history' && (!r.history.length ? <Empty title="No daily updates in this period" /> : (
          <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Date', 'Task', 'Summary', 'Progress', 'Hours', 'Status', 'Blockers'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
            <tbody className="divide-y divide-slate-100">{r.history.map((h: any, i: number) => (
              <tr key={i}><td className="td whitespace-nowrap">{fmtDate(h.date)}</td><td className="td"><span className="font-mono text-xs text-brand-600">{h.taskCode}</span> <span className="text-xs">{h.taskTitle}</span></td><td className="td text-xs text-slate-700">{h.summary}</td><td className="td">{h.progress}%</td><td className="td">{fmtHours(h.hours)}</td><td className="td"><Badge>{h.status}</Badge></td><td className="td text-xs text-amber-700">{h.blockers}</td></tr>
            ))}</tbody></table></div>
        ))}
        {tab === 'tasks' && (!r.tasks.length ? <Empty title="No tasks in this period" /> : (
          <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Task ID', 'Task', 'Status', 'Start', 'Planned End', 'Closed', 'Est', 'Actual', 'Delay'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
            <tbody className="divide-y divide-slate-100">{r.tasks.map((t: any) => (
              <tr key={t.taskId}><td className="td"><Link to={`/tasks/${t.taskId}`} className="font-mono text-xs text-brand-600">{t.code}</Link></td><td className="td">{t.title}</td><td className="td"><Badge>{t.status}</Badge></td><td className="td whitespace-nowrap">{fmtDate(t.startDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.plannedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.actualCompletionDate)}</td><td className="td">{fmtHours(t.estimatedHours)}</td><td className="td">{fmtHours(t.actualHours)}</td><td className="td text-rose-600">{t.delayDays || ''}</td></tr>
            ))}</tbody></table></div>
        ))}
      </Card>
    </div>
  );
}

export default function UserProfile() {
  const { id } = useParams();
  return <EmployeePerformance userId={Number(id)} />;
}
