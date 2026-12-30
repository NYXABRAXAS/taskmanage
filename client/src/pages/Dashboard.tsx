import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router-dom';
import {
  ListChecks, CalendarPlus, CheckCircle2, Loader, Hourglass, AlertOctagon, PauseCircle, Eye, Percent, Gauge, FlaskConical, ServerCog, Clock, ArrowRight,
} from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, Kpi, Loading, ErrorBox, Avatar, StatusBadge, PriorityBadge, Empty, PageHeader, cx } from '../components/ui';
import DateFilter, { type Range } from '../components/DateFilter';
import { Bars, Donut, Trend } from '../components/charts';
import { fmtDate, fmtPct, timeAgo, fmtHours, todayIST } from '../lib/format';

const dShort = (s: string) => (s ? new Date(`${s}T00:00:00Z`).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', timeZone: 'UTC' }) : s);
const mShort = (s: string) => new Date(`${s}-01T00:00:00Z`).toLocaleDateString('en-GB', { month: 'short', year: '2-digit', timeZone: 'UTC' });

export default function Dashboard() {
  const { user, isManager, can } = useAuth();
  const [range, setRange] = useState<Range>({ preset: 'month' });
  const [scope, setScope] = useState<'team' | 'me'>(isManager || can('REPORTS_ALL') ? 'team' : 'me');
  const nav = useNavigate();
  const { data, isLoading, error } = useQuery<any>({ queryKey: ['dashboard', range, scope], queryFn: () => api.get('/dashboard', { ...range, scope: scope === 'me' ? 'me' : undefined }) });
  const go = (params: Record<string, string>) => {
    const p = new URLSearchParams({ ...params, ...(scope === 'me' ? { mine: '1' } : {}) });
    nav(`/tasks?${p.toString()}`);
  };
  const hour = new Date().getHours();
  const greet = hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
  const c = data?.cards;
  return (
    <div>
      <PageHeader title={`${greet}, ${user?.name.split(' ')[0]} 👋`} subtitle={data ? `Showing ${fmtDate(data.from)} – ${fmtDate(data.to)}${data.personal ? ' · your tasks' : ' · whole team'}` : 'Loading…'}
        actions={<>
          {(isManager || can('REPORTS_ALL')) && (
            <div className="flex rounded-lg border border-slate-200 bg-white p-0.5 text-xs">
              {(['team', 'me'] as const).map((s) => <button key={s} onClick={() => setScope(s)} className={cx('rounded-md px-2.5 py-1.5 font-medium', scope === s ? 'bg-slate-900 text-white' : 'text-slate-600')}>{s === 'team' ? 'Team' : 'Only me'}</button>)}
            </div>
          )}
          <DateFilter value={range} onChange={setRange} />
        </>} />
      <ErrorBox error={error} />
      {isLoading || !c ? <Loading /> : (
        <>
          <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">
            <Kpi label="Total Tasks" value={c.totalTasks} icon={<ListChecks className="h-5 w-5" />} onClick={() => go({ view: 'active' })} hint="Active or completed in period" />
            <Kpi label="Tasks Assigned Today" value={c.assignedToday} tone="violet" icon={<CalendarPlus className="h-5 w-5" />} onClick={() => go({ createdFrom: todayIST(), createdTo: todayIST() })} />
            <Kpi label="Completed" value={c.completed} tone="green" icon={<CheckCircle2 className="h-5 w-5" />} onClick={() => go({ view: 'completed', completedFrom: data.from, completedTo: data.to })} />
            <Kpi label="In Progress" value={c.inProgress} tone="blue" icon={<Loader className="h-5 w-5" />} onClick={() => go({ view: 'inprogress' })} />
            <Kpi label="Pending" value={c.pending} tone="amber" icon={<Hourglass className="h-5 w-5" />} onClick={() => go({ view: 'pending' })} />
            <Kpi label="Overdue" value={c.overdue} tone="red" icon={<AlertOctagon className="h-5 w-5" />} onClick={() => go({ view: 'overdue' })} />
            <Kpi label="On Hold" value={c.onHold} tone="slate" icon={<PauseCircle className="h-5 w-5" />} onClick={() => go({ view: 'onhold' })} />
            <Kpi label="Awaiting Review" value={c.awaitingReview} tone="cyan" icon={<Eye className="h-5 w-5" />} onClick={() => go({ view: 'review' })} />
            <Kpi label="Testing Pending" value={c.testingPending} tone="violet" icon={<FlaskConical className="h-5 w-5" />} onClick={() => go({ view: 'testing' })} />
            <Kpi label="Hosting Pending" value={c.hostingPending} tone="violet" icon={<ServerCog className="h-5 w-5" />} onClick={() => go({ view: 'hosting' })} />
            <Kpi label="Completion %" value={fmtPct(c.completionPct)} tone="green" icon={<Percent className="h-5 w-5" />} hint="Completed ÷ (completed + open)" onClick={() => go({ view: 'completed', completedFrom: data.from, completedTo: data.to })} />
            <Kpi label="Avg. Productivity" value={fmtPct(c.onTimeRate)} tone="brand" icon={<Gauge className="h-5 w-5" />} onClick={() => nav('/analytics')}
              hint={<>On-time completion · effort var. {c.effortVariancePct == null ? '—' : `${c.effortVariancePct > 0 ? '+' : ''}${Math.round(c.effortVariancePct)}%`}</>} />
          </div>

          <div className="mt-5 grid gap-4 xl:grid-cols-3">
            <Card title="Daily task completion" subtitle="Click a bar to open that day's completions" className="xl:col-span-2">
              <Bars data={data.charts.daily} x="date" xFormatter={dShort} rightAxis={false}
                series={[{ key: 'completed', name: 'Completed', color: '#10b981' }, { key: 'assigned', name: 'Assigned', color: '#6366f1' }, { key: 'hours', name: 'Hours logged', type: 'line', color: '#f59e0b' }]}
                onClick={(r) => go({ view: 'completed', completedFrom: r.date, completedTo: r.date })} />
            </Card>
            <Card title="Pending vs completed" subtitle="Click a segment to drill down">
              <Donut data={data.charts.pendingVsCompleted.map((d: any, i: number) => ({ ...d, color: ['#10b981', '#6366f1', '#06b6d4', '#8b5cf6', '#d946ef', '#ef4444'][i] }))} onClick={(d) => go({ view: d.key === 'completed' ? 'completed' : d.key, ...(d.key === 'completed' ? { completedFrom: data.from, completedTo: data.to } : {}) })} />
            </Card>
            <Card title="Monthly completion trend" subtitle="Last 6 months">
              <Trend data={data.charts.monthly} x="month" xFormatter={mShort} series={[{ key: 'assigned', name: 'Assigned', color: '#6366f1' }, { key: 'completed', name: 'Completed', color: '#10b981' }, { key: 'onTime', name: 'On time', color: '#06b6d4' }]} />
            </Card>
            <Card title="Employee-wise productivity" subtitle="Completed tasks & on-time %" className="xl:col-span-2">
              {data.charts.employees.length ? (
                <Bars data={data.charts.employees} x="name" rightAxis xFormatter={(n) => String(n).split(' ')[0]}
                  series={[{ key: 'completed', name: 'Completed', color: '#4f46e5' }, { key: 'overdue', name: 'Overdue', color: '#ef4444' }, { key: 'onTimeRate', name: 'On-time %', type: 'line', color: '#10b981', yAxisId: 'r' }]}
                  onClick={(r) => go({ assigneeId: String(r.userId) })} />
              ) : <Empty title="No activity in this period" />}
            </Card>
            <Card title="Overdue tasks analysis" subtitle="Days beyond deadline">
              <Bars data={data.charts.overdueBuckets} x="name" series={[{ key: 'value', name: 'Overdue tasks', color: '#ef4444' }]} height={180} onClick={() => go({ view: 'overdue' })} />
              <div className="mt-3 space-y-1.5">
                {data.charts.overdueByEmployee.slice(0, 5).map((o: any) => (
                  <div key={o.name} className="flex items-center justify-between text-xs"><span className="text-slate-600">{o.name}</span><span className="chip bg-rose-50 text-rose-700">{o.value} overdue</span></div>
                ))}
              </div>
            </Card>
            <Card title="Department-wise distribution">
              <Bars data={data.charts.departments} x="name" height={240} series={[{ key: 'completed', name: 'Completed', color: '#10b981', stack: 'a' }, { key: 'open', name: 'Open', color: '#6366f1', stack: 'a' }]} onClick={(r) => r.id && go({ departmentId: String(r.id) })} />
            </Card>
            <Card title="Estimated vs actual hours" subtitle="Tasks completed in period">
              {data.charts.employees.length ? <Bars data={data.charts.employees} x="name" height={240} xFormatter={(n) => String(n).split(' ')[0]} series={[{ key: 'estimatedHours', name: 'Estimated', color: '#94a3b8' }, { key: 'actualHours', name: 'Actual', color: '#4f46e5' }]} /> : <Empty title="No completed tasks" />}
            </Card>
            <Card title="Employee workload" subtitle="Open tasks & remaining estimated hours">
              {data.charts.workload.length ? <Bars data={data.charts.workload.slice(0, 10)} x="name" horizontal height={260} series={[{ key: 'open', name: 'Open', color: '#6366f1' }, { key: 'overdue', name: 'Overdue', color: '#ef4444' }]} onClick={(r) => go({ assigneeId: String(r.userId), view: 'active' })} /> : <Empty title="No open work" />}
            </Card>
          </div>

          <div className="mt-4 grid gap-4 lg:grid-cols-2">
            <Card title="Due in the next 3 days" actions={<Link to="/calendar" className="text-xs font-medium text-brand-600 hover:underline">Calendar →</Link>} bodyClass="p-0">
              {!data.dueSoon.length ? <Empty title="Nothing due soon" /> : (
                <ul className="divide-y divide-slate-100">
                  {data.dueSoon.map((t: any) => (
                    <li key={t.id}><Link to={`/tasks/${t.id}`} className="flex items-center gap-3 px-4 py-2.5 hover:bg-slate-50">
                      <div className="min-w-0 flex-1"><p className="truncate text-sm font-medium text-slate-800"><span className="font-mono text-xs text-brand-600">{t.code}</span> {t.title}</p><p className="text-xs text-slate-500">{t.assignee} · due {fmtDate(t.deadline)}</p></div>
                      <PriorityBadge p={t.priority} /><StatusBadge label={t.statusLabel} color={t.statusColor} />
                    </Link></li>
                  ))}
                </ul>
              )}
            </Card>
            <Card title="Latest work updates" actions={<Link to="/updates" className="text-xs font-medium text-brand-600 hover:underline">All updates <ArrowRight className="inline h-3 w-3" /></Link>} bodyClass="p-0">
              {!data.recentUpdates.length ? <Empty title="No updates yet" /> : (
                <ul className="divide-y divide-slate-100">
                  {data.recentUpdates.map((u: any) => (
                    <li key={u.id}><Link to={`/tasks/${u.task.id}`} className="flex gap-3 px-4 py-2.5 hover:bg-slate-50">
                      <Avatar name={u.user} size="sm" />
                      <div className="min-w-0 flex-1"><p className="text-sm text-slate-700"><b className="font-medium">{u.user}</b> · <span className="font-mono text-xs text-brand-600">{u.task.code}</span></p><p className="line-clamp-1 text-xs text-slate-500">{u.summary}</p></div>
                      <div className="text-right text-[11px] text-slate-400"><p>{u.progress}% · {fmtHours(u.hours)}</p><p className="flex items-center gap-1"><Clock className="h-3 w-3" />{timeAgo(u.createdAt)}</p></div>
                    </Link></li>
                  ))}
                </ul>
              )}
            </Card>
          </div>
        </>
      )}
    </div>
  );
}
