import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { ListTodo, Play, NotebookPen, Send, CheckCircle2, Clock, Hand, AlertTriangle, Timer as TimerIcon, FlaskConical, XCircle, ServerCog } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Empty, StatusBadge, PriorityBadge, Progress, Kpi, Tabs, cx, confirmDialog } from '../components/ui';
import { UpdateProgressModal, ManualTimeModal } from '../components/TaskActions';
import { useTimer } from '../components/Layout';
import { fmtDate, fmtHours, timeAgo } from '../lib/format';
import type { Paged, Task } from '../lib/types';

export default function MyTasks() {
  const { settings, can, user, isManager } = useAuth();
  const qc = useQueryClient();
  type Tab = 'active' | 'review' | 'testing' | 'hosting' | 'completed' | 'all';
  const [sp, setSp] = useSearchParams();
  const tab: Tab = (['review', 'testing', 'hosting', 'completed', 'all'] as Tab[]).find((x) => x === sp.get('tab')) || 'active';
  const setTab = (x: Tab) => setSp(x === 'active' ? {} : { tab: x }, { replace: true });
  const [upd, setUpd] = useState<Task | null>(null);
  const [manual, setManual] = useState<Task | null>(null);
  const view = tab === 'all' ? undefined : tab;
  const { data, isLoading } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', tab], queryFn: () => api.get('/tasks', { mine: 1, view, pageSize: 500, sort: 'deadline', dir: 'asc' }) });
  const { data: status } = useQuery<any>({ queryKey: ['my-status'], queryFn: () => api.get('/updates/my-status') });
  const { data: counts } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', 'counts'], queryFn: () => api.get('/tasks', { mine: 1, view: 'active', pageSize: 500 }) });
  const { data: reviewCount } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', 'review-count'], queryFn: () => api.get('/tasks', { mine: 1, view: 'review', pageSize: 1 }) });
  const { data: testCount } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', 'testing-count'], queryFn: () => api.get('/tasks', { mine: 1, view: 'testing', pageSize: 1 }) });
  const { data: hostCount } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'mine', 'hosting-count'], queryFn: () => api.get('/tasks', { mine: 1, view: 'hosting', pageSize: 1 }) });
  const { data: timer } = useTimer();
  const inv = () => ['tasks', 'task', 'timer', 'my-status', 'dashboard'].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
  const act = useMutation({
    mutationFn: ({ id, a, body }: { id: number; a: string; body?: any }) => api.post(`/tasks/${id}/${a}`, body || {}),
    onSuccess: (_r, v) => { toast.success({ accept: 'Task accepted', start: 'Task started', submit: 'Submitted for review', 'test-result': 'Result saved – sent back to the reviewer', 'hosting-pending': 'Moved to Hosting Pending', 'hosting-done': 'Hosting completed' }[v.a] || 'Done'); inv(); },
    onError: (e: any) => toast.error(e.message),
  });
  const startTimer = useMutation({ mutationFn: (id: number) => api.post('/time/timer/start', { taskId: id }), onSuccess: () => { toast.success('Timer started'); inv(); }, onError: (e: any) => toast.error(e.message) });
  const submit = async (t: Task) => {
    const r = await confirmDialog({ title: `Submit ${t.code} for review?`, message: 'Your manager will review and approve or request changes.', reason: true, reasonLabel: 'Note for reviewer (optional)', confirmText: 'Submit' });
    if (r.ok) act.mutate({ id: t.id, a: 'submit', body: { comment: r.reason } });
  };
  const testResult = async (t: Task, passed: boolean) => {
    const r = await confirmDialog({ title: `${t.code}: testing ${passed ? 'passed' : 'failed'}?`, message: 'The task goes back to the reviewer with your result.', reason: passed ? true : 'required', reasonLabel: passed ? 'Test notes (optional)' : 'What failed? (mandatory)', confirmText: 'Save result' });
    if (r.ok) act.mutate({ id: t.id, a: 'test-result', body: { result: passed ? 'PASSED' : 'FAILED', comment: r.reason } });
  };
  const hosting = async (t: Task, done: boolean) => {
    const back = t.hostingFromCategory === 'TESTING' ? 'The task goes back to Testing Pending, so you can test it.' : 'The task goes back to where it was before.';
    const r = await confirmDialog({ title: `${t.code}: hosting ${done ? 'completed' : 'pending'}?`, message: done ? back : 'The task waits in Hosting Pending until hosting is completed.', reason: true, reasonLabel: 'Note (optional)', confirmText: 'Confirm' });
    if (r.ok) act.mutate({ id: t.id, a: done ? 'hosting-done' : 'hosting-pending', body: { comment: r.reason } });
  };
  const active = counts?.items || [];
  const updatedIds: number[] = status?.updatedTaskIds || [];
  const pendingUpdate = active.filter((t) => !updatedIds.includes(t.id) && ['ACTIVE', 'WAITING'].includes(t.statusCategory));
  const manualAllowed = can('MANUAL_TIME') || settings?.allowEmployeeManualTime;

  return (
    <div>
      <PageHeader icon={<ListTodo className="h-5 w-5" />} title="My Tasks" subtitle="Everything assigned to you. Update progress every day so your manager sees it instantly." />
      <div className="mb-4 grid grid-cols-2 gap-3 lg:grid-cols-4">
        <Kpi label="Open tasks" value={active.length} icon={<ListTodo className="h-5 w-5" />} />
        <Kpi label="Overdue" value={active.filter((t) => t.isOverdue).length} tone="red" icon={<AlertTriangle className="h-5 w-5" />} />
        <Kpi label="Hours logged today" value={fmtHours(status?.hoursToday || 0)} tone="green" icon={<Clock className="h-5 w-5" />} hint={`Target ${settings?.hoursPerDay ?? 9}h/day`} />
        <Kpi label="Updates pending today" value={pendingUpdate.length} tone="amber" icon={<NotebookPen className="h-5 w-5" />} hint={pendingUpdate.length ? 'Tasks in progress without today’s update' : 'All caught up ✔'} />
      </div>
      <Tabs value={tab} onChange={setTab} className="mb-3" tabs={[{ value: 'active', label: 'Active', count: active.length }, { value: 'review', label: 'Under review', count: reviewCount?.total }, { value: 'testing', label: 'Testing pending', count: testCount?.total }, { value: 'hosting', label: 'Hosting pending', count: hostCount?.total }, { value: 'completed', label: 'Completed' }, { value: 'all', label: 'All history' }]} />
      <Card bodyClass="p-0">
        {isLoading ? <Loading /> : !data?.items.length ? <Empty title="No tasks here" hint="New assignments will appear here and in your notifications." /> : (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-100">
              <thead className="bg-slate-50/80"><tr>
                {['Task ID', 'Task Name', 'Assigned', 'Planned End', 'Priority', 'Status', 'Completion', 'Est.', 'Actual', 'Last Updated', 'Remarks', ''].map((h) => <th key={h} className="th">{h}</th>)}
              </tr></thead>
              <tbody className="divide-y divide-slate-100 bg-white">
                {data.items.map((t) => {
                  const closed = ['DONE', 'CLOSED'].includes(t.statusCategory);
                  const running = timer?.taskId === t.id;
                  return (
                    <tr key={t.id} className="hover:bg-slate-50/60">
                      <td className="td whitespace-nowrap"><Link to={`/tasks/${t.id}`} className="font-mono text-xs font-semibold text-brand-600 hover:underline">{t.code}</Link></td>
                      <td className="td min-w-[220px] max-w-[340px]">
                        <Link to={`/tasks/${t.id}`} className="font-medium text-slate-800 hover:text-brand-700">{t.title}</Link>
                        <p className="text-xs text-slate-400">{t.project?.name}{['testing', 'hosting'].includes(tab) && ` · Developer: ${t.assignee?.name || t.legacyAssigneeName || '—'}`}{updatedIds.includes(t.id) && <span className="ml-1 text-emerald-600">· updated today ✔</span>}</p>
                        {t.statusCategory === 'TESTING' && t.testerId === user?.id && <div className="mt-1.5 flex flex-wrap gap-1.5">
                              <button className="btn-success btn-sm" onClick={() => testResult(t, true)}><CheckCircle2 className="h-3.5 w-3.5" />Passed</button>
                              <button className="btn-secondary btn-sm text-rose-700" onClick={() => testResult(t, false)}><XCircle className="h-3.5 w-3.5" />Failed</button>
                              <button className="btn-secondary btn-sm" onClick={() => hosting(t, false)}><ServerCog className="h-3.5 w-3.5" />Hosting pending</button>
                        </div>}
                        {t.statusCategory === 'HOSTING' && (isManager || (t.hostingFromCategory === 'TESTING' ? t.testerId === user?.id : t.hostingFromCategory !== 'REVIEW')) && <div className="mt-1.5"><button className="btn-success btn-sm" onClick={() => hosting(t, true)}><ServerCog className="h-3.5 w-3.5" />Hosting completed</button></div>}
                      </td>
                      <td className="td whitespace-nowrap text-xs text-slate-600">{fmtDate(t.startDate)}</td>
                      <td className={cx('td whitespace-nowrap text-xs', t.isOverdue ? 'font-semibold text-rose-600' : 'text-slate-600')}>{fmtDate(t.deadline)}{t.isOverdue && <p>{t.delayDays}d overdue</p>}</td>
                      <td className="td"><PriorityBadge p={t.priority} /></td>
                      <td className="td"><StatusBadge label={t.statusLabel} color={t.statusColor} /></td>
                      <td className="td min-w-[110px]"><Progress value={t.progress} /></td>
                      <td className="td text-right text-xs tabular-nums">{fmtHours(t.estimatedHours)}</td>
                      <td className="td text-right text-xs tabular-nums">{fmtHours(t.actualHours)}</td>
                      <td className="td whitespace-nowrap text-xs text-slate-500">{t.lastUpdatedAt ? timeAgo(t.lastUpdatedAt) : '—'}</td>
                      <td className="td max-w-[200px] text-xs text-slate-500"><span className="line-clamp-2">{t.latestRemark || '—'}</span></td>
                      <td className="td whitespace-nowrap text-right">
                        {!closed && (
                          <div className="flex justify-end gap-1">
                            {!t.acceptedAt && t.statusCategory === 'OPEN' && <button className="btn-secondary btn-sm" onClick={() => act.mutate({ id: t.id, a: 'accept' })}><Hand className="h-3.5 w-3.5" />Accept</button>}
                            {t.statusCategory === 'OPEN' && <button className="btn-secondary btn-sm" onClick={() => act.mutate({ id: t.id, a: 'start' })}><Play className="h-3.5 w-3.5" />Start</button>}
                            {t.statusCategory === 'TESTING' && (t.testerId === user?.id ? <>
                              <button className={cx('btn-sm', running ? 'btn bg-emerald-50 text-emerald-700' : 'btn-secondary')} disabled={running} onClick={() => startTimer.mutate(t.id)}><TimerIcon className="h-3.5 w-3.5" />{running ? 'Running' : 'Timer'}</button>
                            </> : <span className="chip bg-violet-50 text-violet-700"><FlaskConical className="h-3 w-3" />With {t.tester?.name}</span>)}
                            {!['REVIEW', 'TESTING', 'HOSTING'].includes(t.statusCategory) && <>
                              <button className={cx('btn-sm', running ? 'btn bg-emerald-50 text-emerald-700' : 'btn-secondary')} title="Start timer" disabled={running} onClick={() => startTimer.mutate(t.id)}><TimerIcon className="h-3.5 w-3.5" />{running ? 'Running' : 'Timer'}</button>
                              <button className="btn-primary btn-sm" onClick={() => setUpd(t)}><NotebookPen className="h-3.5 w-3.5" />Update</button>
                              {['ACTIVE', 'WAITING'].includes(t.statusCategory) && <button className="btn-success btn-sm" onClick={() => submit(t)}><Send className="h-3.5 w-3.5" />Submit</button>}
                            </>}
                            {manualAllowed && !['REVIEW', 'TESTING', 'HOSTING'].includes(t.statusCategory) && <button className="btn-ghost btn-sm" title="Manual time entry" onClick={() => setManual(t)}><Clock className="h-3.5 w-3.5" /></button>}
                            {t.statusCategory === 'REVIEW' && <span className="chip bg-cyan-50 text-cyan-700">Awaiting review</span>}
                          </div>
                        )}
                        {t.statusCategory === 'DONE' && <span className="chip bg-emerald-50 text-emerald-700"><CheckCircle2 className="h-3 w-3" />Done {fmtDate(t.actualCompletionDate)}</span>}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>
      <UpdateProgressModal task={upd} open={!!upd} onClose={() => setUpd(null)} />
      <ManualTimeModal task={manual} open={!!manual} onClose={() => setManual(null)} />
    </div>
  );
}
