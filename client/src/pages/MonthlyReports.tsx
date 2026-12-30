import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { CalendarRange, FileDown, FileSpreadsheet } from 'lucide-react';
import { api, download } from '../lib/api';
import { Card, PageHeader, Loading, Kpi, Tabs, Empty, Badge, useLookups, useDirectory, cx } from '../components/ui';
import { Bars } from '../components/charts';
import { EmployeePerformance } from './UserProfile';
import { fmtDate, fmtHours, fmtPct, todayIST } from '../lib/format';

type T = 'month' | 'week' | 'custom' | 'employee' | 'project' | 'delay';
export default function MonthlyReports() {
  const [tab, setTab] = useState<T>('month');
  const [month, setMonth] = useState(todayIST().slice(0, 7));
  const [weekDate, setWeekDate] = useState(todayIST());
  const [from, setFrom] = useState(todayIST().slice(0, 8) + '01');
  const [to, setTo] = useState(todayIST());
  const [dept, setDept] = useState('');
  const [project, setProject] = useState('');
  const [emp, setEmp] = useState('');
  const { data: lk } = useLookups();
  const { data: people } = useDirectory();
  const q: any = tab === 'month' ? { type: 'month', month } : tab === 'week' ? { type: 'week', date: weekDate } : tab === 'custom' || tab === 'project' || tab === 'delay' ? { from, to } : {};
  q.departmentId = dept; q.projectId = project;
  const periodEnabled = ['month', 'week', 'custom', 'project'].includes(tab);
  const { data: r, isLoading } = useQuery<any>({ queryKey: ['period', q], queryFn: () => api.get('/reports/period', q), enabled: periodEnabled });
  const { data: d, isLoading: dl } = useQuery<any>({ queryKey: ['delay', q], queryFn: () => api.get('/reports/delay', q), enabled: tab === 'delay' });
  const exp = (format: string) => {
    const p = tab === 'delay' ? download('/reports/delay', { ...q, format }) : download('/reports/period/export', { ...q, format });
    toast.promise(p, { loading: 'Preparing…', success: 'Downloaded', error: (e) => e.message });
  };
  return (
    <div>
      <PageHeader icon={<CalendarRange className="h-5 w-5" />} title="Reports" subtitle="Weekly, monthly, employee, project and delay analysis — with Excel, PDF and CSV export."
        actions={tab !== 'employee' && <><button className="btn-secondary" onClick={() => exp('pdf')}><FileDown className="h-4 w-4" />PDF</button><button className="btn-secondary" onClick={() => exp('xlsx')}><FileSpreadsheet className="h-4 w-4" />Excel</button><button className="btn-ghost" onClick={() => exp('csv')}>CSV</button></>} />
      <Tabs value={tab} onChange={setTab} className="mb-4" tabs={[{ value: 'month', label: 'Monthly' }, { value: 'week', label: 'Weekly' }, { value: 'custom', label: 'Custom range' }, { value: 'employee', label: 'Employee performance' }, { value: 'project', label: 'Project-wise' }, { value: 'delay', label: 'Delay analysis' }]} />
      <div className="card mb-4 flex flex-wrap items-end gap-3 p-3">
        {tab === 'month' && <label className="text-xs text-slate-500">Month<input type="month" className="input mt-0.5" value={month} onChange={(e) => setMonth(e.target.value)} /></label>}
        {tab === 'week' && <label className="text-xs text-slate-500">Any day in the week<input type="date" className="input mt-0.5" value={weekDate} onChange={(e) => setWeekDate(e.target.value)} /></label>}
        {['custom', 'project', 'delay'].includes(tab) && <><label className="text-xs text-slate-500">From<input type="date" className="input mt-0.5" value={from} onChange={(e) => setFrom(e.target.value)} /></label><label className="text-xs text-slate-500">To<input type="date" className="input mt-0.5" value={to} onChange={(e) => setTo(e.target.value)} /></label></>}
        {tab === 'employee' && <label className="text-xs text-slate-500">Employee<select className="input mt-0.5" value={emp} onChange={(e) => setEmp(e.target.value)}><option value="">Select…</option>{people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
        {tab !== 'employee' && <>
          <label className="text-xs text-slate-500">Department<select className="input mt-0.5" value={dept} onChange={(e) => setDept(e.target.value)}><option value="">All</option>{lk?.departments.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
          <label className="text-xs text-slate-500">Project<select className="input mt-0.5" value={project} onChange={(e) => setProject(e.target.value)}><option value="">All</option>{lk?.projects.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
        </>}
        {r && periodEnabled && <span className="ml-auto pb-2 text-sm font-medium text-slate-600">{fmtDate(r.from)} – {fmtDate(r.to)}</span>}
      </div>

      {tab === 'employee' && (emp ? <EmployeePerformance userId={Number(emp)} /> : <Card><Empty title="Choose an employee to see their performance report" /></Card>)}

      {periodEnabled && (isLoading || !r ? <Loading /> : tab === 'project' ? <ProjectView r={r} /> : <PeriodView r={r} />)}

      {tab === 'delay' && (dl || !d ? <Loading /> : (
        <>
          <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-5">
            <Kpi label="Delayed tasks" value={d.summary.total} tone="red" /><Kpi label="Completed late" value={d.summary.completedLate} tone="amber" /><Kpi label="Open & overdue" value={d.summary.openOverdue} tone="red" />
            <Kpi label="Avg delay (days)" value={d.summary.avgDelay} tone="slate" /><Kpi label="External dependency" value={d.summary.external} tone="violet" />
          </div>
          <div className="grid gap-4 xl:grid-cols-4">
            <Card title="Delay by employee"><Bars data={d.byEmployee} x="name" horizontal height={Math.max(180, d.byEmployee.length * 34)} series={[{ key: 'count', name: 'Tasks', color: '#ef4444' }, { key: 'days', name: 'Total days', color: '#f59e0b' }]} /></Card>
            <Card bodyClass="p-0" className="xl:col-span-3">
              {!d.tasks.length ? <Empty title="No delayed tasks in this period 🎉" /> : (
                <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Task', 'Type', 'Responsible', 'Planned', 'Revised', 'Closed', 'Delay', 'Reason for delay', 'External dependencies'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
                  <tbody className="divide-y divide-slate-100">{d.tasks.map((t: any) => (
                    <tr key={t.taskId}><td className="td min-w-[220px]"><Link to={`/tasks/${t.taskId}`} className="font-mono text-xs text-brand-600">{t.code}</Link> {t.title}</td><td className="td"><Badge tone={t.kind === 'Completed late' ? 'amber' : 'red'}>{t.kind}</Badge></td><td className="td whitespace-nowrap">{t.responsible}</td>
                      <td className="td whitespace-nowrap">{fmtDate(t.plannedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.revisedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.actualCompletionDate)}</td>
                      <td className="td font-semibold text-rose-600">{t.delayDays}d</td><td className="td max-w-[260px] text-xs text-slate-600">{t.reason}</td><td className="td max-w-[200px] text-xs text-violet-700">{t.externalDependencies}</td></tr>
                  ))}</tbody></table></div>
              )}
            </Card>
          </div>
        </>
      ))}
    </div>
  );
}

const pct = (v: number | null) => <span className={cx('tabular-nums', v == null ? 'text-slate-400' : v >= 80 ? 'text-emerald-600' : v >= 50 ? 'text-amber-600' : 'text-rose-600')}>{fmtPct(v)}</span>;
function PeriodView({ r }: { r: any }) {
  const s = r.summary;
  const dShort = (x: string) => new Date(`${x}T00:00:00Z`).toLocaleDateString('en-GB', { day: '2-digit', month: 'short', timeZone: 'UTC' });
  return (
    <>
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-6">
        <Kpi label="Assigned" value={s.assigned} /><Kpi label="Completed" value={s.completed} tone="green" /><Kpi label="In progress (end)" value={s.inProgress} tone="blue" /><Kpi label="Under review (end)" value={s.underReview} tone="cyan" /><Kpi label="Testing pending (end)" value={s.testingPending} tone="violet" /><Kpi label="Hosting pending (end)" value={s.hostingPending} tone="violet" /><Kpi label="Pending (end)" value={s.pending} tone="amber" />
        <Kpi label="Overdue (end)" value={s.overdue} tone="red" /><Kpi label="Completed late" value={s.delayedCompletions} tone="amber" /><Kpi label="Hours logged" value={fmtHours(s.hoursLogged)} tone="cyan" />
        <Kpi label="On-time completion" value={fmtPct(s.onTimeRate)} tone="green" /><Kpi label="Task completion rate" value={fmtPct(s.completionRate)} tone="blue" />
        <Kpi label="Schedule adherence" value={fmtPct(s.scheduleAdherence)} tone="violet" /><Kpi label="Effort variance" value={s.effortVariancePct == null ? '—' : `${s.effortVariancePct > 0 ? '+' : ''}${Math.round(s.effortVariancePct)}%`} tone="slate" />
        <Kpi label="Est. hours (done)" value={fmtHours(s.estimatedHours)} tone="slate" /><Kpi label="Actual hours (done)" value={fmtHours(s.actualHours)} tone="slate" />
      </div>
      <Card title="Daily trend" className="mt-4"><Bars data={r.trend} x="date" xFormatter={dShort} series={[{ key: 'assigned', name: 'Assigned', color: '#6366f1' }, { key: 'completed', name: 'Completed', color: '#10b981' }, { key: 'hours', name: 'Hours', type: 'line', color: '#f59e0b' }]} /></Card>
      <Card title="Employee performance" className="mt-4" bodyClass="p-0">
        <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Employee', 'Assigned', 'Active', 'Completed', 'In prog.', 'Review', 'Testing', 'Hosting', 'Pending', 'Overdue', 'Cancelled', 'On-time %', 'Completion rate', 'Schedule adh.', 'Avg days', 'Est h', 'Actual h', 'Effort var.', 'Logged h'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{r.employees.map((e: any) => (
            <tr key={e.userId} className="hover:bg-slate-50/60"><td className="td whitespace-nowrap"><Link to={`/users/${e.userId}`} className="font-medium text-slate-800 hover:text-brand-700">{e.name}</Link></td>
              <td className="td text-center">{e.assigned}</td><td className="td text-center">{e.activeInPeriod}</td><td className="td text-center font-semibold text-emerald-600">{e.completed}</td><td className="td text-center">{e.inProgress}</td><td className="td text-center">{e.underReview}</td><td className="td text-center">{e.testingPending}</td><td className="td text-center">{e.hostingPending}</td><td className="td text-center">{e.pending}</td>
              <td className="td text-center text-rose-600">{e.overdue || ''}</td><td className="td text-center">{e.cancelled || ''}</td><td className="td text-center">{pct(e.onTimeRate)}</td><td className="td text-center">{pct(e.completionRate)}</td><td className="td text-center">{pct(e.scheduleAdherence)}</td>
              <td className="td text-center">{e.avgCompletionDays ?? '—'}</td><td className="td text-center">{fmtHours(e.estimatedHours)}</td><td className="td text-center">{fmtHours(e.actualHours)}</td>
              <td className={cx('td text-center', e.effortVariancePct > 10 ? 'text-rose-600' : 'text-slate-600')}>{e.effortVariancePct == null ? '—' : `${Math.round(e.effortVariancePct)}%`}</td><td className="td text-center">{fmtHours(e.hoursLogged)}</td></tr>
          ))}</tbody></table></div>
      </Card>
      <Card title={`Task register (${r.tasks.length})`} className="mt-4" bodyClass="p-0">
        <div className="max-h-[520px] overflow-auto"><table className="min-w-full text-sm"><thead className="sticky top-0 bg-slate-50"><tr>{['Task ID', 'Employee', 'Task', 'Status', 'Start', 'Planned End', 'Revised', 'Closed', 'Est', 'Actual', 'Delay', 'Remarks'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{r.tasks.map((t: any) => (
            <tr key={t.taskId}><td className="td whitespace-nowrap"><Link to={`/tasks/${t.taskId}`} className="font-mono text-xs text-brand-600">{t.code}</Link></td><td className="td whitespace-nowrap">{t.employees}</td><td className="td min-w-[220px]">{t.title}</td><td className="td"><Badge>{t.status}</Badge></td>
              <td className="td whitespace-nowrap">{fmtDate(t.startDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.plannedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.revisedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(t.actualCompletionDate)}</td>
              <td className="td">{fmtHours(t.estimatedHours)}</td><td className="td">{fmtHours(t.actualHours)}</td><td className="td text-rose-600">{t.delayDays || ''}</td><td className="td max-w-[220px] text-xs text-slate-500">{t.remarks}</td></tr>
          ))}</tbody></table></div>
      </Card>
    </>
  );
}
function ProjectView({ r }: { r: any }) {
  return (
    <>
      <Card title="Project / client performance"><Bars data={r.projects} x="name" series={[{ key: 'completed', name: 'Completed', color: '#10b981' }, { key: 'inProgress', name: 'In progress', color: '#6366f1' }, { key: 'underReview', name: 'Under review', color: '#06b6d4' }, { key: 'testingPending', name: 'Testing pending', color: '#8b5cf6' }, { key: 'hostingPending', name: 'Hosting pending', color: '#d946ef' }, { key: 'pending', name: 'Pending', color: '#f59e0b' }, { key: 'overdue', name: 'Overdue', color: '#ef4444' }]} /></Card>
      <Card className="mt-4" bodyClass="p-0">
        <div className="overflow-x-auto"><table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Project', 'Active', 'Assigned', 'Completed', 'Review', 'Testing', 'Hosting', 'Pending', 'Overdue', 'On-time %', 'Completion rate', 'Est h', 'Actual h', 'Effort var.', 'Logged h'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{r.projects.map((p: any) => (
            <tr key={p.name}><td className="td font-medium">{p.name}</td><td className="td text-center">{p.activeInPeriod}</td><td className="td text-center">{p.assigned}</td><td className="td text-center text-emerald-600">{p.completed}</td><td className="td text-center">{p.underReview}</td><td className="td text-center">{p.testingPending}</td><td className="td text-center">{p.hostingPending}</td><td className="td text-center">{p.pending}</td><td className="td text-center text-rose-600">{p.overdue || ''}</td>
              <td className="td text-center">{pct(p.onTimeRate)}</td><td className="td text-center">{pct(p.completionRate)}</td><td className="td text-center">{fmtHours(p.estimatedHours)}</td><td className="td text-center">{fmtHours(p.actualHours)}</td><td className="td text-center">{p.effortVariancePct == null ? '—' : `${Math.round(p.effortVariancePct)}%`}</td><td className="td text-center">{fmtHours(p.hoursLogged)}</td></tr>
          ))}</tbody></table></div>
      </Card>
    </>
  );
}
