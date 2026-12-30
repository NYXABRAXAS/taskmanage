import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { NotebookPen, AlertTriangle, CheckCircle2, Clock, Paperclip } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Empty, Avatar, Badge, Tabs, Progress, StatusBadge, useDirectory, cx } from '../components/ui';
import { UpdateProgressModal } from '../components/TaskActions';
import { fmtDate, fmtDateTime, fmtHours, todayIST, addDays } from '../lib/format';
import type { Paged, Task } from '../lib/types';

export default function DailyUpdates({ initialTab }: { initialTab?: 'feed' | 'mine' | 'time' }) {
  const { isManager, can } = useAuth();
  const mgr = isManager || can('REPORTS_ALL');
  const [tab, setTab] = useState<'mine' | 'feed' | 'time'>(initialTab || (mgr ? 'feed' : 'mine'));
  return (
    <div>
      <PageHeader icon={<NotebookPen className="h-5 w-5" />} title="Daily Work Updates" subtitle="Every update is stored as a separate dated record — earlier updates are never overwritten." />
      <Tabs value={tab} onChange={setTab} className="mb-4" tabs={[{ value: 'mine', label: 'Submit my updates' }, { value: 'feed', label: mgr ? 'Team updates' : 'My update history' }, { value: 'time', label: mgr ? 'Timesheets & approvals' : 'My timesheet' }]} />
      {tab === 'mine' && <MineTab />}
      {tab === 'feed' && <FeedTab mgr={mgr} />}
      {tab === 'time' && <TimeTab mgr={mgr} />}
    </div>
  );
}

function MineTab() {
  const [upd, setUpd] = useState<Task | null>(null);
  const { data, isLoading } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', 'active-upd'], queryFn: () => api.get('/tasks', { mine: 1, view: 'active', pageSize: 500, sort: 'deadline', dir: 'asc' }) });
  const { data: st } = useQuery<any>({ queryKey: ['my-status'], queryFn: () => api.get('/updates/my-status') });
  const done: number[] = st?.updatedTaskIds || [];
  if (isLoading) return <Loading />;
  const items = (data?.items || []).filter((t) => !['REVIEW', 'TESTING', 'HOSTING'].includes(t.statusCategory));
  return (
    <>
      <div className="mb-3 flex flex-wrap items-center gap-3 rounded-xl border border-brand-100 bg-brand-50/60 px-4 py-3 text-sm text-brand-900">
        <CheckCircle2 className="h-5 w-5 text-brand-600" />
        <span>Today ({fmtDate(todayIST())}): <b>{done.length}</b> of <b>{items.length}</b> active tasks updated · <b>{fmtHours(st?.hoursToday || 0)}</b> logged</span>
      </div>
      {!items.length ? <Card><Empty title="No active tasks assigned to you" /></Card> : (
        <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
          {items.map((t) => (
            <div key={t.id} className={cx('card flex flex-col p-4', done.includes(t.id) && 'border-emerald-200')}>
              <div className="flex items-start justify-between gap-2">
                <Link to={`/tasks/${t.id}`} className="font-mono text-xs font-semibold text-brand-600">{t.code}</Link>
                {done.includes(t.id) ? <Badge tone="green">Updated today</Badge> : <Badge tone="amber">Update pending</Badge>}
              </div>
              <p className="mt-1 line-clamp-2 font-medium text-slate-800">{t.title}</p>
              <div className="mt-2 flex flex-wrap items-center gap-2 text-xs text-slate-500"><StatusBadge label={t.statusLabel} color={t.statusColor} /><span>Due {fmtDate(t.deadline)}</span>{t.isOverdue && <Badge tone="red">{t.delayDays}d overdue</Badge>}</div>
              <Progress value={t.progress} className="mt-3" />
              <div className="mt-1 text-[11px] text-slate-400">Est {fmtHours(t.estimatedHours)} · Actual {fmtHours(t.actualHours)}</div>
              <button className="btn-primary btn-sm mt-3 self-start" onClick={() => setUpd(t)}><NotebookPen className="h-3.5 w-3.5" />{done.includes(t.id) ? 'Add another update' : 'Update progress'}</button>
            </div>
          ))}
        </div>
      )}
      <UpdateProgressModal task={upd} open={!!upd} onClose={() => setUpd(null)} />
    </>
  );
}

function FeedTab({ mgr }: { mgr: boolean }) {
  const [from, setFrom] = useState(mgr ? todayIST() : addDays(todayIST(), -14));
  const [to, setTo] = useState(todayIST());
  const [userId, setUserId] = useState('');
  const [blockers, setBlockers] = useState(false);
  const { data: people } = useDirectory();
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['updates', from, to, userId, blockers], queryFn: () => api.get('/updates', { from, to, userId, blockers: blockers ? 1 : undefined }) });
  const groups = useMemo(() => {
    const g: Record<string, any[]> = {};
    (data || []).forEach((u) => { const k = `${u.updateDate}|${u.user.name}`; (g[k] ||= []).push(u); });
    return Object.entries(g);
  }, [data]);
  const missing = useMemo(() => {
    if (!mgr || from !== to || !people) return [];
    const reported = new Set((data || []).map((u) => u.user.id));
    return people.filter((p) => p.role !== 'SUPER_ADMIN' && !reported.has(p.id));
  }, [data, people, mgr, from, to]);
  return (
    <div className="grid gap-4 lg:grid-cols-4">
      <div className="space-y-4 lg:col-span-3">
        <div className="card flex flex-wrap items-end gap-3 p-3">
          <label className="text-xs text-slate-500">From<input type="date" className="input mt-0.5" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
          <label className="text-xs text-slate-500">To<input type="date" className="input mt-0.5" value={to} onChange={(e) => setTo(e.target.value)} /></label>
          {mgr && <label className="text-xs text-slate-500">Employee<select className="input mt-0.5" value={userId} onChange={(e) => setUserId(e.target.value)}><option value="">Everyone</option>{people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
          <label className="flex items-center gap-1.5 pb-2 text-sm text-slate-600"><input type="checkbox" className="accent-brand-600" checked={blockers} onChange={(e) => setBlockers(e.target.checked)} />Only with blockers</label>
          <span className="ml-auto pb-2 text-xs text-slate-500">{data?.length || 0} updates · {fmtHours((data || []).reduce((s, u) => s + u.hoursSpent, 0))}</span>
        </div>
        {isLoading ? <Loading /> : !groups.length ? <Card><Empty title="No updates for this period" /></Card> : groups.map(([k, list]) => {
          const [date, name] = k.split('|');
          return (
            <Card key={k} title={<span className="flex items-center gap-2"><Avatar name={name} size="sm" />{name}<span className="font-normal text-slate-400">· {fmtDate(date)}</span></span>}
              actions={<span className="text-xs text-slate-500">{list.length} update(s) · {fmtHours(list.reduce((s, u) => s + u.hoursSpent, 0))}</span>} bodyClass="p-0">
              <ul className="divide-y divide-slate-100">
                {list.map((u) => (
                  <li key={u.id} className="px-4 py-3">
                    <div className="flex flex-wrap items-center gap-2 text-xs">
                      <Link to={`/tasks/${u.task.id}`} className="font-mono font-semibold text-brand-600">{u.task.code}</Link>
                      <span className="font-medium text-slate-700">{u.task.title}</span>
                      <Badge>{u.statusLabel}</Badge><Badge tone="brand">{u.progress}%</Badge><Badge tone="green">{fmtHours(u.hoursSpent)}</Badge>
                      <span className="ml-auto text-slate-400">{fmtDateTime(u.createdAt)}</span>
                    </div>
                    <p className="mt-1 text-sm text-slate-800">{u.summary}</p>
                    {(u.workCompleted || u.remainingWork || u.nextDayPlan) && (
                      <div className="mt-1 grid gap-x-4 text-xs text-slate-600 sm:grid-cols-3">
                        {u.workCompleted && <p><b className="text-slate-500">Done:</b> {u.workCompleted}</p>}
                        {u.remainingWork && <p><b className="text-slate-500">Remaining:</b> {u.remainingWork}</p>}
                        {u.nextDayPlan && <p><b className="text-slate-500">Tomorrow:</b> {u.nextDayPlan}</p>}
                      </div>
                    )}
                    {u.blockers && <p className="mt-1 flex items-start gap-1 rounded-md bg-amber-50 px-2 py-1 text-xs text-amber-800"><AlertTriangle className="mt-0.5 h-3 w-3" /><b>{u.blockerType ? `${u.blockerType.toLowerCase()}:` : 'Blocker:'}</b> {u.blockers}</p>}
                    {u.attachments?.length > 0 && <div className="mt-1 flex flex-wrap gap-1">{u.attachments.map((a: any) => <a key={a.id} href={`/api/attachments/${a.id}/download?inline=1`} target="_blank" rel="noreferrer" className="chip bg-slate-100 text-slate-700"><Paperclip className="h-3 w-3" />{a.fileName}</a>)}</div>}
                  </li>
                ))}
              </ul>
            </Card>
          );
        })}
      </div>
      {mgr && (
        <div className="space-y-4">
          <Card title="Not yet reported" subtitle={from === to ? fmtDate(from) : 'Select a single day'}>
            {from !== to ? <p className="text-xs text-slate-400">Choose the same From/To date to see who hasn't submitted.</p> : !missing.length ? <p className="text-sm text-emerald-600">Everyone has reported ✔</p> : (
              <ul className="space-y-2">{missing.map((p) => <li key={p.id} className="flex items-center gap-2 text-sm"><Avatar name={p.name} size="sm" />{p.name}{p.availability === 'ON_LEAVE' && <Badge tone="amber">On leave</Badge>}</li>)}</ul>
            )}
          </Card>
        </div>
      )}
    </div>
  );
}

function TimeTab({ mgr }: { mgr: boolean }) {
  const qc = useQueryClient();
  const [from, setFrom] = useState(addDays(todayIST(), -6));
  const [to, setTo] = useState(todayIST());
  const [userId, setUserId] = useState('');
  const [approval, setApproval] = useState('');
  const { data: people } = useDirectory();
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['time', from, to, userId, approval], queryFn: () => api.get('/time/entries', { from, to, userId, approval }) });
  const decide = useMutation({ mutationFn: ({ id, approve }: any) => api.post(`/time/entries/${id}/decision`, { approve }), onSuccess: () => { toast.success('Saved'); qc.invalidateQueries({ queryKey: ['time'] }); }, onError: (e: any) => toast.error(e.message) });
  const totals = useMemo(() => {
    const m: Record<string, number> = {};
    (data || []).filter((e) => e.approval === 'APPROVED').forEach((e) => { m[e.user.name] = (m[e.user.name] || 0) + e.hours; });
    return Object.entries(m).sort((a, b) => b[1] - a[1]);
  }, [data]);
  return (
    <div className="grid gap-4 lg:grid-cols-4">
      <div className="lg:col-span-3">
        <Card bodyClass="p-0">
          <div className="flex flex-wrap items-end gap-3 border-b border-slate-100 p-3">
            <label className="text-xs text-slate-500">From<input type="date" className="input mt-0.5" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
            <label className="text-xs text-slate-500">To<input type="date" className="input mt-0.5" value={to} onChange={(e) => setTo(e.target.value)} /></label>
            {mgr && <label className="text-xs text-slate-500">Employee<select className="input mt-0.5" value={userId} onChange={(e) => setUserId(e.target.value)}><option value="">Everyone</option>{people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
            <label className="text-xs text-slate-500">Approval<select className="input mt-0.5" value={approval} onChange={(e) => setApproval(e.target.value)}><option value="">Any</option><option value="PENDING">Pending</option><option value="APPROVED">Approved</option><option value="REJECTED">Rejected</option></select></label>
          </div>
          {isLoading ? <Loading /> : !data?.length ? <Empty title="No time entries" icon={<Clock className="h-6 w-6" />} /> : (
            <div className="overflow-x-auto">
              <table className="min-w-full text-sm">
                <thead className="bg-slate-50/80"><tr>{['Date', 'Employee', 'Task', 'Hours', 'Source', 'Note', 'Status', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
                <tbody className="divide-y divide-slate-100">
                  {data.map((e) => (
                    <tr key={e.id}>
                      <td className="td whitespace-nowrap">{fmtDate(e.entryDate)}</td><td className="td whitespace-nowrap">{e.user.name}</td>
                      <td className="td"><Link to={`/tasks/${e.task.id}`} className="font-mono text-xs text-brand-600">{e.task.code}</Link> <span className="text-xs text-slate-600">{e.task.title}</span></td>
                      <td className="td tabular-nums">{fmtHours(e.hours)}</td>
                      <td className="td"><Badge tone={e.source === 'TIMER' ? 'green' : e.source === 'MANUAL' ? 'violet' : 'blue'}>{e.source.replace('_', ' ').toLowerCase()}</Badge></td>
                      <td className="td max-w-[220px] text-xs text-slate-500">{e.note}</td>
                      <td className="td"><Badge tone={e.approval === 'APPROVED' ? 'green' : e.approval === 'PENDING' ? 'amber' : 'red'}>{e.approval.toLowerCase()}</Badge></td>
                      <td className="td whitespace-nowrap text-right">{can(mgr) && e.approval === 'PENDING' && <><button className="btn-success btn-sm" onClick={() => decide.mutate({ id: e.id, approve: true })}>Approve</button> <button className="btn-secondary btn-sm" onClick={() => decide.mutate({ id: e.id, approve: false })}>Reject</button></>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>
      </div>
      <Card title="Approved hours" subtitle={`${fmtDate(from)} – ${fmtDate(to)}`}>
        {!totals.length ? <p className="text-sm text-slate-400">No approved time.</p> : <ul className="space-y-2">{totals.map(([n, h]) => <li key={n} className="flex items-center justify-between text-sm"><span className="flex items-center gap-2"><Avatar name={n} size="sm" />{n}</span><b className="tabular-nums">{fmtHours(h)}</b></li>)}</ul>}
      </Card>
    </div>
  );
}
const can = (b: boolean) => b;
