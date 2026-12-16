import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { BarChart3, Info } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Avatar, cx } from '../components/ui';
import DateFilter, { type Range } from '../components/DateFilter';
import { Bars } from '../components/charts';
import { EmployeePerformance } from './UserProfile';
import { fmtPct, fmtHours } from '../lib/format';

export default function Analytics() {
  const { user, can } = useAuth();
  if (!can('REPORTS_ALL')) return (<div><PageHeader icon={<BarChart3 className="h-5 w-5" />} title="My Productivity" subtitle="Your personal performance metrics." /><EmployeePerformance userId={user!.id} /></div>);
  return <TeamAnalytics />;
}

function TeamAnalytics() {
  const [range, setRange] = useState<Range>({ preset: 'month' });
  const { data: r, isLoading } = useQuery<any>({ queryKey: ['period', 'analytics', range], queryFn: () => api.get('/reports/period', range) });
  const bar = (v: number | null, color: string) => (
    <div className="flex items-center gap-2"><div className="h-1.5 w-20 overflow-hidden rounded-full bg-slate-100"><div className={cx('h-full rounded-full', color)} style={{ width: `${Math.max(0, Math.min(100, v ?? 0))}%` }} /></div><span className="w-10 text-xs tabular-nums text-slate-600">{fmtPct(v)}</span></div>
  );
  return (
    <div>
      <PageHeader icon={<BarChart3 className="h-5 w-5" />} title="Productivity Analytics" subtitle="Four separate measures — no single blended “productivity score”." actions={<DateFilter value={range} onChange={setRange} />} />
      <div className="mb-4 grid gap-3 md:grid-cols-2 xl:grid-cols-4">
        {[
          ['Effort variance', '(Actual hours − Estimated hours) ÷ Estimated, for tasks completed in the period. Negative = finished under estimate.'],
          ['Schedule adherence', 'Share of tasks active in the period that are on schedule: completed on/before planned date, or still open and not past their deadline.'],
          ['On-time completion rate', 'Completed tasks finished on or before the planned end date ÷ all completed tasks.'],
          ['Task completion rate', 'Tasks completed in the period ÷ tasks that were active (assigned and not closed) in the period.'],
        ].map(([t, d]) => <div key={t} className="card p-3"><p className="flex items-center gap-1.5 text-sm font-semibold text-slate-800"><Info className="h-4 w-4 text-brand-500" />{t}</p><p className="mt-1 text-xs text-slate-500">{d}</p></div>)}
      </div>
      {isLoading || !r ? <Loading /> : (
        <>
          <div className="grid gap-4 xl:grid-cols-2">
            <Card title="On-time completion & completion rate by employee"><Bars data={r.employees.filter((e: any) => e.activeInPeriod)} x="name" xFormatter={(n) => String(n).split(' ')[0]} series={[{ key: 'onTimeRate', name: 'On-time %', color: '#10b981' }, { key: 'completionRate', name: 'Completion rate %', color: '#6366f1' }, { key: 'scheduleAdherence', name: 'Schedule adherence %', color: '#a855f7' }]} /></Card>
            <Card title="Estimated vs actual hours (completed tasks)"><Bars data={r.employees.filter((e: any) => e.completed)} x="name" xFormatter={(n) => String(n).split(' ')[0]} series={[{ key: 'estimatedHours', name: 'Estimated', color: '#94a3b8' }, { key: 'actualHours', name: 'Actual', color: '#4f46e5' }, { key: 'hoursLogged', name: 'Logged in period', color: '#06b6d4' }]} /></Card>
          </div>
          <Card title="Employee scorecard" className="mt-4" bodyClass="p-0">
            <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Employee', 'Completed', 'Active', 'Overdue', 'On-time completion', 'Task completion rate', 'Schedule adherence', 'Effort variance', 'Avg completion (days)', 'Hours logged'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
              <tbody className="divide-y divide-slate-100">{r.employees.map((e: any) => (
                <tr key={e.userId} className="hover:bg-slate-50/60">
                  <td className="td whitespace-nowrap"><Link to={`/users/${e.userId}`} className="flex items-center gap-2 font-medium text-slate-800 hover:text-brand-700"><Avatar name={e.name} size="sm" />{e.name}</Link></td>
                  <td className="td text-center font-semibold">{e.completed}</td><td className="td text-center">{e.activeInPeriod}</td><td className="td text-center text-rose-600">{e.overdue || ''}</td>
                  <td className="td">{bar(e.onTimeRate, 'bg-emerald-500')}</td><td className="td">{bar(e.completionRate, 'bg-brand-500')}</td><td className="td">{bar(e.scheduleAdherence, 'bg-violet-500')}</td>
                  <td className={cx('td text-center tabular-nums', e.effortVariancePct > 10 ? 'text-rose-600' : e.effortVariancePct < -10 ? 'text-emerald-600' : 'text-slate-600')}>{e.effortVariancePct == null ? '—' : `${e.effortVariancePct > 0 ? '+' : ''}${Math.round(e.effortVariancePct)}%`}</td>
                  <td className="td text-center">{e.avgCompletionDays ?? '—'}</td><td className="td text-center">{fmtHours(e.hoursLogged)}</td>
                </tr>
              ))}</tbody></table></div>
          </Card>
        </>
      )}
    </div>
  );
}
