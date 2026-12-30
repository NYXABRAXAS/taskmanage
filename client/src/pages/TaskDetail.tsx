import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import {
  Pencil, NotebookPen, Timer, Send, CheckCircle2, RotateCcw, Undo2, Copy, Archive, Trash2, MoreHorizontal, Paperclip, Download, Link2, AlertTriangle,
  MessageSquare, History, Clock, ShieldCheck, FlaskConical, ServerCog, XCircle, Lock, Hand, Play, ArchiveRestore, X,
} from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, Loading, StatusBadge, PriorityBadge, Progress, Tabs, Avatar, Empty, Badge, Dropdown, MenuItem, confirmDialog, cx, useLookups, Field } from '../components/ui';
import { UpdateProgressModal, ManualTimeModal, ForwardTestingModal } from '../components/TaskActions';
import { fmtDate, fmtDateTime, fmtHours, timeAgo } from '../lib/format';

export default function TaskDetail() {
  const { id } = useParams();
  const nav = useNavigate();
  const qc = useQueryClient();
  const { can, isManager, user, settings } = useAuth();
  const { data: lk } = useLookups();
  const [tab, setTab] = useState<'updates' | 'comments' | 'time' | 'files' | 'deps' | 'approvals' | 'history'>('updates');
  const [upd, setUpd] = useState(false);
  const [manual, setManual] = useState(false);
  const [forward, setForward] = useState(false);
  const { data: t, isLoading, error } = useQuery<any>({ queryKey: ['task', id], queryFn: () => api.get(`/tasks/${id}`) });
  const inv = () => ['task', 'tasks', 'task-updates', 'comments', 'time', 'history', 'timer', 'dashboard'].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
  const run = useMutation({
    mutationFn: ({ path, method = 'post', body }: { path: string; method?: 'post' | 'patch' | 'del'; body?: any }) => (api as any)[method](`/tasks/${id}${path}`, body),
    onSuccess: (_r, v: any) => { toast.success(v.msg || 'Done'); inv(); if (v.after) v.after(_r); },
    onError: (e: any) => toast.error(e.message),
  });
  const timer = useMutation({ mutationFn: () => api.post('/time/timer/start', { taskId: Number(id) }), onSuccess: () => { toast.success('Timer started'); inv(); }, onError: (e: any) => toast.error(e.message) });

  if (isLoading) return <Loading />;
  if (error || !t) return <div className="card p-10 text-center text-sm text-slate-500">{(error as any)?.message || 'Task not found'}</div>;

  const P = t.permissions;
  const inTesting = t.statusCategory === 'TESTING';
  const inHosting = t.statusCategory === 'HOSTING';
  const closed = ['DONE', 'CLOSED'].includes(t.statusCategory);
  const wf = async (path: string, title: string, opts: { reason?: boolean | 'required'; label?: string; msg: string; danger?: boolean; body?: any }) => {
    const r = await confirmDialog({ title, reason: opts.reason, reasonLabel: opts.label, danger: opts.danger, confirmText: 'Confirm' });
    if (!r.ok) return;
    run.mutate({ path, body: { comment: r.reason, reason: r.reason, ...(opts.body || {}) }, msg: opts.msg } as any);
  };
  const changeStatus = async (key: string) => {
    const target = lk?.statuses.find((s) => s.key === key);
    const fromDone = t.statusCategory === 'DONE';
    const r = await confirmDialog({ title: `Change status to “${target?.label}”?`, reason: fromDone ? 'required' : true, reasonLabel: fromDone ? 'Reason for reopening (mandatory)' : 'Comment (optional)' });
    if (r.ok) run.mutate({ path: '/status', method: 'patch', body: { status: key, reason: r.reason, comment: r.reason }, msg: 'Status updated' } as any);
  };
  const manualAllowed = can('MANUAL_TIME') || settings?.allowEmployeeManualTime;

  return (
    <div>
      {t.deletedAt && <div className="mb-3 rounded-lg border border-rose-200 bg-rose-50 px-4 py-2 text-sm text-rose-700">This task was deleted on {fmtDateTime(t.deletedAt)}. It is kept for audit purposes. {can('TASK_DELETE') && <button className="ml-2 underline" onClick={() => run.mutate({ path: '/restore', msg: 'Task restored' } as any)}>Restore</button>}</div>}
      {t.isArchived && <div className="mb-3 rounded-lg border border-amber-200 bg-amber-50 px-4 py-2 text-sm text-amber-800">This task is archived.</div>}
      {t.blockedBy > 0 && !closed && <div className="mb-3 flex items-center gap-2 rounded-lg border border-amber-200 bg-amber-50 px-4 py-2 text-sm text-amber-800"><Lock className="h-4 w-4" />Blocked by {t.blockedBy} unfinished dependenc{t.blockedBy === 1 ? 'y' : 'ies'}.</div>}

      {/* Header */}
      <div className="card mb-4 p-5">
        <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2 text-sm">
              <span className="font-mono font-semibold text-brand-600">{t.code}</span>
              {t.legacyTaskId && <Badge>Excel {t.sourceSheet} · {t.legacyTaskId}</Badge>}
              <StatusBadge label={t.statusLabel} color={t.statusColor} />
              <PriorityBadge p={t.priority} />
              {(inTesting || t.hostingFromCategory === 'TESTING') && t.tester && <Badge tone="violet"><FlaskConical className="h-3 w-3" />With {t.tester.name}</Badge>}
              {t.testResult && t.statusCategory === 'REVIEW' && <Badge tone={t.testResult === 'PASSED' ? 'green' : 'red'}>Testing {t.testResult.toLowerCase()}{t.tester ? ` · ${t.tester.name}` : ''}</Badge>}
              {t.isOverdue && <Badge tone="red"><AlertTriangle className="h-3 w-3" />Overdue {t.delayDays}d</Badge>}
              {t.recurringTask && <Badge tone="violet">Recurring · {t.recurringTask.frequency.toLowerCase()}</Badge>}
            </div>
            <h1 className="mt-2 text-xl font-semibold text-slate-900">{t.title}</h1>
            <p className="mt-1 text-sm text-slate-500">{t.project?.name || 'No project'} · {t.department?.name || 'No department'} · {t.category?.name || 'No category'} · created by {t.createdBy?.name || 'system'} {timeAgo(t.createdAt)}</p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            {P.isMember && !closed && !t.acceptedAt && <button className="btn-secondary" onClick={() => run.mutate({ path: '/accept', msg: 'Task accepted' } as any)}><Hand className="h-4 w-4" />Accept</button>}
            {P.isMember && t.statusCategory === 'OPEN' && <button className="btn-secondary" onClick={() => run.mutate({ path: '/start', msg: 'Work started' } as any)}><Play className="h-4 w-4" />Start work</button>}
            {P.test && <>
              <button className="btn-secondary" onClick={() => timer.mutate()}><Timer className="h-4 w-4" />Start timer</button>
              <button className="btn-success" onClick={() => wf('/test-result', 'Testing passed?', { reason: true, label: 'Test notes (optional)', msg: 'Result saved – sent back to the reviewer', body: { result: 'PASSED' } })}><CheckCircle2 className="h-4 w-4" />Testing passed</button>
              <button className="btn-secondary text-rose-700" onClick={() => wf('/test-result', 'Testing failed', { reason: 'required', label: 'What failed? (mandatory)', msg: 'Result saved – sent back to the reviewer', body: { result: 'FAILED' } })}><XCircle className="h-4 w-4" />Testing failed</button>
              <button className="btn-secondary" onClick={() => wf('/hosting-pending', 'Hosting is not completed yet?', { reason: true, label: 'Note (optional)', msg: 'Moved to Hosting Pending' })}><ServerCog className="h-4 w-4" />Hosting pending</button>
            </>}
            {P.hostingDone && <button className="btn-success" onClick={() => wf('/hosting-done', 'Hosting completed?', { reason: true, label: 'Note (optional)', msg: 'Hosting completed' })}><ServerCog className="h-4 w-4" />{t.hostingFromCategory === 'TESTING' ? 'Hosting completed – start testing' : 'Hosting completed'}</button>}
            {P.update && !closed && t.statusCategory !== 'REVIEW' && !inTesting && !inHosting && <>
              <button className="btn-secondary" onClick={() => timer.mutate()}><Timer className="h-4 w-4" />Start timer</button>
              <button className="btn-primary" onClick={() => setUpd(true)}><NotebookPen className="h-4 w-4" />Update progress</button>
            </>}
            {P.isMember && ['ACTIVE', 'WAITING'].includes(t.statusCategory) && <button className="btn-success" onClick={() => wf('/submit', 'Submit for review?', { reason: true, label: 'Note for reviewer (optional)', msg: 'Submitted for review' })}><Send className="h-4 w-4" />Submit for review</button>}
            {P.review && t.statusCategory === 'REVIEW' && <>
              <button className="btn-success" onClick={() => wf('/approve', t.testResult ? 'Approve and mark as completed?' : 'Approve directly, without testing?', { reason: true, label: 'Comment (optional)', msg: 'Task approved & completed' })}><CheckCircle2 className="h-4 w-4" />{t.testResult ? 'Approve' : 'Approve directly'}</button>
              <button className="btn-primary" onClick={() => setForward(true)}><FlaskConical className="h-4 w-4" />{t.testResult ? 'Test again' : 'Forward to testing'}</button>
              <button className="btn-secondary text-amber-700" onClick={() => wf('/request-changes', 'Request changes', { reason: 'required', label: 'What needs to change? (mandatory)', msg: 'Sent back for rework' })}><Undo2 className="h-4 w-4" />Request changes</button>
            </>}
            {P.review && inTesting && <>
              <button className="btn-secondary" onClick={() => setForward(true)}><FlaskConical className="h-4 w-4" />Change tester</button>
              <button className="btn-secondary" onClick={() => changeStatus('UNDER_REVIEW')}><Undo2 className="h-4 w-4" />Take back to review</button>
            </>}
            {P.review && closed && <button className="btn-secondary" onClick={() => wf('/reopen', 'Reopen this task', { reason: 'required', label: 'Reason for reopening (mandatory)', msg: 'Task reopened' })}><RotateCcw className="h-4 w-4" />Reopen</button>}
            {P.edit && <button className="btn-secondary" onClick={() => nav(`/tasks/${t.id}/edit`)}><Pencil className="h-4 w-4" />Edit</button>}
            {(P.edit || P.archive || P.delete || manualAllowed) && (
              <Dropdown label={<button className="btn-secondary px-2"><MoreHorizontal className="h-4 w-4" /></button>}>
                {P.edit && <div className="px-3 py-1.5 text-[10px] font-semibold uppercase text-slate-400">Change status</div>}
                {P.edit && lk?.statuses.filter((s) => s.active && s.key !== t.status && s.category !== 'TESTING').map((s) => <MenuItem key={s.key} onClick={() => changeStatus(s.key)}><span className="h-2 w-2 rounded-full" style={{ background: s.color }} />{s.label}</MenuItem>)}
                <div className="my-1 border-t border-slate-100" />
                {manualAllowed && P.update && !closed && <MenuItem icon={<Clock className="h-4 w-4" />} onClick={() => setManual(true)}>Manual time entry</MenuItem>}
                {can('TASK_CREATE') && <MenuItem icon={<Copy className="h-4 w-4" />} onClick={() => run.mutate({ path: '/duplicate', msg: 'Task duplicated', after: (r: any) => nav(`/tasks/${r.id}`) } as any)}>Duplicate</MenuItem>}
                {P.archive && <MenuItem icon={t.isArchived ? <ArchiveRestore className="h-4 w-4" /> : <Archive className="h-4 w-4" />} onClick={() => run.mutate({ path: '/archive', body: { archived: !t.isArchived }, msg: t.isArchived ? 'Unarchived' : 'Archived' } as any)}>{t.isArchived ? 'Unarchive' : 'Archive'}</MenuItem>}
                {P.delete && !t.deletedAt && <MenuItem danger icon={<Trash2 className="h-4 w-4" />} onClick={async () => {
                  const r = await confirmDialog({ title: `Delete ${t.code}?`, message: 'The task will be hidden from lists and reports but kept in the audit history. You can restore it later.', danger: true, reason: 'required', confirmText: 'Delete task' });
                  if (r.ok) run.mutate({ path: '', method: 'del', body: { reason: r.reason }, msg: 'Task deleted', after: () => nav('/tasks') } as any);
                }}>Delete</MenuItem>}
              </Dropdown>
            )}
          </div>
        </div>
      </div>

      <div className="grid gap-4 xl:grid-cols-3">
        <div className="space-y-4 xl:col-span-2">
          {t.description && <Card title="Description"><p className="whitespace-pre-wrap text-sm text-slate-700">{t.description}</p></Card>}
          <Card bodyClass="p-0">
            <div className="px-4 pt-2">
              <Tabs value={tab} onChange={setTab} tabs={[
                { value: 'updates', label: 'Progress history' }, { value: 'comments', label: 'Comments' }, { value: 'time', label: 'Time log' },
                { value: 'files', label: 'Attachments', count: t.attachments.length }, { value: 'deps', label: 'Dependencies', count: t.dependencies.length + t.dependents.length },
                { value: 'approvals', label: 'Approvals', count: t.approvals.length }, { value: 'history', label: 'Audit trail' },
              ]} />
            </div>
            <div className="p-4">
              {tab === 'updates' && <UpdatesTab id={t.id} />}
              {tab === 'comments' && <CommentsTab id={t.id} isManager={isManager} />}
              {tab === 'time' && <TimeTab id={t.id} canApprove={can('TIME_APPROVE')} />}
              {tab === 'files' && <FilesTab t={t} canUpload={P.update || P.test} onChange={inv} userId={user!.id} isManager={isManager} />}
              {tab === 'deps' && <DepsTab t={t} canEdit={P.edit} onChange={inv} />}
              {tab === 'approvals' && <ApprovalsTab items={t.approvals} />}
              {tab === 'history' && <HistoryTab id={t.id} />}
            </div>
          </Card>
        </div>
        <div className="space-y-4">
          <Card title="Progress & effort">
            <Progress value={t.progress} className="mb-4" />
            <dl className="grid grid-cols-2 gap-3 text-sm">
              <Stat k="Estimated hours" v={fmtHours(t.estimatedHours)} />
              <Stat k="Actual hours" v={fmtHours(t.actualHours)} sub={t.legacyActualHours ? `incl. ${fmtHours(t.legacyActualHours)} from Excel` : t.trackedHours ? 'approved time entries' : undefined} />
              <Stat k="Effort variance" v={t.effortVariancePct == null ? '—' : `${t.effortVariancePct > 0 ? '+' : ''}${Math.round(t.effortVariancePct)}%`} tone={t.effortVariancePct > 10 ? 'text-rose-600' : t.effortVariancePct < -10 ? 'text-emerald-600' : undefined} />
              <Stat k="Delay (days)" v={String(t.delayDays)} tone={t.delayDays > 0 ? 'text-rose-600' : 'text-emerald-600'} sub={t.statusCategory === 'DONE' ? 'vs planned end date' : t.isOverdue ? 'past current deadline' : 'on schedule'} />
              {t.legacyProductivity != null && <Stat k="Excel productivity %" v={`${Math.round(t.legacyProductivity * 100)}%`} sub="from source sheet" />}
            </dl>
          </Card>
          <Card title="Details">
            <dl className="space-y-2.5 text-sm">
              <Row k="Assigned to" v={t.assignee ? <span className="flex items-center gap-2"><Avatar name={t.assignee.name} size="sm" />{t.assignee.name}</span> : <span className="text-slate-400">{t.legacyAssigneeName || 'Unassigned'}</span>} />
              {t.members.length > 0 && <Row k="Team members" v={<div className="flex flex-wrap gap-1">{t.members.map((m: any) => <span key={m.id} className="chip bg-slate-100 text-slate-700">{m.name}</span>)}</div>} />}
              <Row k="Start date" v={fmtDate(t.startDate)} />
              <Row k="Planned end date" v={fmtDate(t.plannedEndDate)} />
              <Row k="Revised end date" v={t.revisedEndDate ? <span className="font-medium text-amber-700">{fmtDate(t.revisedEndDate)}</span> : '—'} />
              <Row k="Actual completion" v={fmtDate(t.actualCompletionDate)} />
              <Row k="Accepted" v={t.acceptedAt ? fmtDateTime(t.acceptedAt) : '—'} />
              <Row k="Submitted for review" v={t.submittedAt ? fmtDateTime(t.submittedAt) : '—'} />
              {t.tester && <Row k="Tester" v={<>{t.tester.name}{t.testResult && ` – ${t.testResult.toLowerCase()}`}</>} />}
              {t.sentToTestingAt && <Row k="Sent to testing" v={fmtDateTime(t.sentToTestingAt)} />}
              <Row k="Last activity" v={timeAgo(t.lastActivityAt)} />
              {t.remarks && <Row k="Remarks" v={<span className="whitespace-pre-wrap">{t.remarks}</span>} />}
              {t.tags.length > 0 && <Row k="Tags" v={<div className="flex flex-wrap gap-1">{t.tags.map((x: string) => <Link key={x} to={`/tasks?tag=${encodeURIComponent(x)}`} className="chip bg-brand-50 text-brand-700">#{x}</Link>)}</div>} />}
            </dl>
          </Card>
          {t.assignmentHistory.length > 1 && (
            <Card title="Assignment history">
              <ul className="space-y-2 text-xs">
                {t.assignmentHistory.map((a: any) => (
                  <li key={a.id} className={cx('flex items-center gap-2', !a.active && 'text-slate-400 line-through')}><Avatar name={a.user.name} size="sm" />{a.user.name} <span className="chip bg-slate-100">{a.role === 'PRIMARY' ? 'Owner' : 'Member'}</span><span className="ml-auto">{fmtDate(a.assignedAt)}</span></li>
                ))}
              </ul>
            </Card>
          )}
        </div>
      </div>
      <ForwardTestingModal task={forward ? t : null} onClose={() => setForward(false)} />
      <UpdateProgressModal task={t} open={upd} onClose={() => setUpd(false)} />
      <ManualTimeModal task={t} open={manual} onClose={() => setManual(false)} />
    </div>
  );
}

const Stat = ({ k, v, sub, tone }: { k: string; v: string; sub?: string; tone?: string }) => (
  <div className="rounded-lg bg-slate-50 p-2.5"><dt className="text-[11px] text-slate-500">{k}</dt><dd className={cx('text-lg font-semibold tabular-nums text-slate-800', tone)}>{v}</dd>{sub && <p className="text-[10px] text-slate-400">{sub}</p>}</div>
);
const Row = ({ k, v }: { k: string; v: any }) => (<div className="grid grid-cols-[130px_1fr] gap-2"><dt className="text-slate-500">{k}</dt><dd className="text-slate-800">{v}</dd></div>);

function UpdatesTab({ id }: { id: number }) {
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['task-updates', id], queryFn: () => api.get(`/tasks/${id}/updates`) });
  if (isLoading) return <Loading />;
  if (!data?.length) return <Empty title="No progress updates yet" hint="Each daily update is stored separately and never overwritten." />;
  return (
    <ol className="relative space-y-5 border-l-2 border-slate-100 pl-5">
      {data.map((u) => (
        <li key={u.id} className="relative">
          <span className="absolute -left-[27px] top-1 h-3 w-3 rounded-full border-2 border-white bg-brand-500 ring-2 ring-brand-100" />
          <div className="flex flex-wrap items-center gap-2 text-xs text-slate-500">
            <b className="text-sm text-slate-800">{fmtDate(u.updateDate)}</b><span>· {u.user.name}</span><span className="chip bg-slate-100 text-slate-700">{u.statusLabel}</span>
            <span className="chip bg-brand-50 text-brand-700">{u.progress}%</span><span className="chip bg-emerald-50 text-emerald-700">{fmtHours(u.hoursSpent)}</span>
            <span className="ml-auto text-[10px]">{fmtDateTime(u.createdAt)}</span>
          </div>
          <p className="mt-1 text-sm text-slate-800">{u.summary}</p>
          <div className="mt-1 grid gap-1 text-xs text-slate-600 sm:grid-cols-2">
            {u.workCompleted && <p><b className="text-slate-500">Completed:</b> {u.workCompleted}</p>}
            {u.remainingWork && <p><b className="text-slate-500">Remaining:</b> {u.remainingWork}</p>}
            {u.expectedCompletionDate && <p><b className="text-slate-500">Expected completion:</b> {fmtDate(u.expectedCompletionDate)}</p>}
            {u.nextDayPlan && <p><b className="text-slate-500">Next day:</b> {u.nextDayPlan}</p>}
          </div>
          {u.blockers && <p className="mt-1.5 rounded-md bg-amber-50 px-2 py-1 text-xs text-amber-800"><b>Blocker{u.blockerType ? ` (${u.blockerType.toLowerCase()})` : ''}:</b> {u.blockers}</p>}
          {u.attachments?.length > 0 && <div className="mt-1.5 flex flex-wrap gap-1">{u.attachments.map((a: any) => <a key={a.id} href={`/api/attachments/${a.id}/download?inline=1`} target="_blank" rel="noreferrer" className="chip bg-slate-100 text-slate-700 hover:bg-slate-200"><Paperclip className="h-3 w-3" />{a.fileName}</a>)}</div>}
        </li>
      ))}
    </ol>
  );
}

function CommentsTab({ id, isManager }: { id: number; isManager: boolean }) {
  const qc = useQueryClient();
  const [body, setBody] = useState(''); const [internal, setInternal] = useState(false);
  const { data } = useQuery<any[]>({ queryKey: ['comments', id], queryFn: () => api.get(`/tasks/${id}/comments`) });
  const add = useMutation({ mutationFn: () => api.post(`/tasks/${id}/comments`, { body, isInternal: internal }), onSuccess: () => { setBody(''); qc.invalidateQueries({ queryKey: ['comments', id] }); }, onError: (e: any) => toast.error(e.message) });
  return (
    <div>
      <div className="space-y-3">
        {!data?.length && <Empty title="No comments yet" icon={<MessageSquare className="h-6 w-6" />} />}
        {data?.map((c) => (
          <div key={c.id} className="flex gap-3">
            <Avatar name={c.user.name} size="sm" />
            <div className={cx('flex-1 rounded-lg px-3 py-2', c.isInternal ? 'border border-amber-200 bg-amber-50' : 'bg-slate-50')}>
              <p className="text-xs text-slate-500"><b className="text-slate-700">{c.user.name}</b> · {fmtDateTime(c.createdAt)} {c.isInternal && <span className="chip bg-amber-100 text-amber-800">Internal – managers only</span>}</p>
              <p className="mt-0.5 whitespace-pre-wrap text-sm text-slate-800">{c.body}</p>
            </div>
          </div>
        ))}
      </div>
      <div className="mt-4 rounded-lg border border-slate-200 p-2">
        <textarea className="w-full resize-none px-1 text-sm outline-none" rows={3} placeholder="Write a comment…" value={body} onChange={(e) => setBody(e.target.value)} />
        <div className="flex items-center justify-between">
          {isManager ? <label className="flex items-center gap-1.5 text-xs text-slate-600"><input type="checkbox" className="accent-amber-600" checked={internal} onChange={(e) => setInternal(e.target.checked)} />Internal note (hidden from employees)</label> : <span />}
          <button className="btn-primary btn-sm" disabled={!body.trim() || add.isPending} onClick={() => add.mutate()}>Comment</button>
        </div>
      </div>
    </div>
  );
}

function TimeTab({ id, canApprove }: { id: number; canApprove: boolean }) {
  const qc = useQueryClient();
  const { data } = useQuery<any[]>({ queryKey: ['time', 'task', id], queryFn: () => api.get('/time/entries', { taskId: id }) });
  const decide = useMutation({ mutationFn: ({ eid, approve }: any) => api.post(`/time/entries/${eid}/decision`, { approve }), onSuccess: () => { qc.invalidateQueries({ queryKey: ['time'] }); qc.invalidateQueries({ queryKey: ['task'] }); }, onError: (e: any) => toast.error(e.message) });
  if (!data?.length) return <Empty title="No time logged yet" icon={<Clock className="h-6 w-6" />} />;
  const total = data.filter((e) => e.approval === 'APPROVED').reduce((s, e) => s + e.hours, 0);
  return (
    <div>
      <p className="mb-2 text-sm text-slate-600">Approved total: <b>{fmtHours(total)}</b></p>
      <div className="overflow-x-auto">
        <table className="min-w-full text-sm"><thead><tr>{['Date', 'Person', 'Hours', 'Source', 'Note', 'Status', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">
            {data.map((e) => (
              <tr key={e.id}>
                <td className="td whitespace-nowrap">{fmtDate(e.entryDate)}</td><td className="td">{e.user.name}</td><td className="td tabular-nums">{fmtHours(e.hours)}</td>
                <td className="td"><Badge tone={e.source === 'TIMER' ? 'green' : e.source === 'MANUAL' ? 'violet' : 'blue'}>{e.source.replace('_', ' ').toLowerCase()}</Badge></td>
                <td className="td text-xs text-slate-500">{e.note}</td>
                <td className="td"><Badge tone={e.approval === 'APPROVED' ? 'green' : e.approval === 'PENDING' ? 'amber' : 'red'}>{e.approval.toLowerCase()}</Badge></td>
                <td className="td whitespace-nowrap text-right">{canApprove && e.approval === 'PENDING' && <><button className="btn-success btn-sm" onClick={() => decide.mutate({ eid: e.id, approve: true })}>Approve</button> <button className="btn-secondary btn-sm" onClick={() => decide.mutate({ eid: e.id, approve: false })}>Reject</button></>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

function FilesTab({ t, canUpload, onChange, userId, isManager }: { t: any; canUpload: boolean; onChange: () => void; userId: number; isManager: boolean }) {
  const up = useMutation({
    mutationFn: (files: File[]) => { const fd = new FormData(); files.forEach((f) => fd.append('files', f)); return api.post(`/tasks/${t.id}/attachments`, fd); },
    onSuccess: () => { toast.success('Uploaded'); onChange(); }, onError: (e: any) => toast.error(e.message),
  });
  const del = useMutation({ mutationFn: (aid: number) => api.del(`/attachments/${aid}`), onSuccess: () => { toast.success('Removed'); onChange(); }, onError: (e: any) => toast.error(e.message) });
  return (
    <div>
      {canUpload && (
        <label className="mb-3 flex cursor-pointer items-center justify-center gap-2 rounded-lg border-2 border-dashed border-slate-200 py-5 text-sm text-slate-500 hover:border-brand-300 hover:bg-brand-50/30">
          <Paperclip className="h-4 w-4" />{up.isPending ? 'Uploading…' : 'Click to upload files (max 15 MB each)'}
          <input type="file" multiple className="hidden" onChange={(e) => e.target.files?.length && up.mutate(Array.from(e.target.files))} />
        </label>
      )}
      {!t.attachments.length ? <Empty title="No attachments" /> : (
        <ul className="divide-y divide-slate-100">
          {t.attachments.map((a: any) => (
            <li key={a.id} className="flex items-center gap-3 py-2">
              <div className="flex h-9 w-9 items-center justify-center rounded-lg bg-slate-100 text-[10px] font-bold uppercase text-slate-500">{a.fileName.split('.').pop()}</div>
              <div className="min-w-0 flex-1"><p className="truncate text-sm font-medium text-slate-800">{a.fileName}</p><p className="text-xs text-slate-400">{(a.size / 1024).toFixed(0)} KB · {a.uploadedBy.name} · {timeAgo(a.createdAt)}</p></div>
              <a className="btn-ghost btn-sm" href={`/api/attachments/${a.id}/download?inline=1`} target="_blank" rel="noreferrer">View</a>
              <a className="btn-ghost btn-sm" href={`/api/attachments/${a.id}/download`}><Download className="h-3.5 w-3.5" /></a>
              {(isManager || a.uploadedBy.id === userId) && <button className="btn-ghost btn-sm text-rose-600" onClick={() => del.mutate(a.id)}><X className="h-3.5 w-3.5" /></button>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function DepsTab({ t, canEdit, onChange }: { t: any; canEdit: boolean; onChange: () => void }) {
  const [q, setQ] = useState('');
  const { data } = useQuery<any>({ queryKey: ['depsearch', q], queryFn: () => api.get('/tasks', { q, pageSize: 8 }), enabled: q.length >= 2 });
  const add = useMutation({ mutationFn: (dependsOnId: number) => api.post(`/tasks/${t.id}/dependencies`, { dependsOnId }), onSuccess: () => { setQ(''); onChange(); }, onError: (e: any) => toast.error(e.message) });
  const rm = useMutation({ mutationFn: (depId: number) => api.del(`/tasks/${t.id}/dependencies/${depId}`), onSuccess: onChange, onError: (e: any) => toast.error(e.message) });
  return (
    <div className="grid gap-5 md:grid-cols-2">
      <div>
        <h4 className="mb-2 flex items-center gap-1.5 text-sm font-semibold text-slate-700"><Link2 className="h-4 w-4" />This task depends on</h4>
        {!t.dependencies.length && <p className="text-sm text-slate-400">No dependencies.</p>}
        <ul className="space-y-1.5">{t.dependencies.map((d: any) => (
          <li key={d.id} className="flex items-center gap-2 rounded-lg border border-slate-200 px-3 py-2 text-sm">
            <Link to={`/tasks/${d.task.id}`} className="font-mono text-xs text-brand-600">{d.task.code}</Link><span className="flex-1 truncate">{d.task.title}</span>
            <Badge tone={['DONE', 'CLOSED'].includes(d.task.statusCategory) ? 'green' : 'amber'}>{d.task.statusLabel}</Badge>
            {canEdit && <button onClick={() => rm.mutate(d.id)} className="text-slate-400 hover:text-rose-600"><X className="h-4 w-4" /></button>}
          </li>))}
        </ul>
        {canEdit && (
          <div className="mt-2">
            <input className="input" placeholder="Search task to add dependency…" value={q} onChange={(e) => setQ(e.target.value)} />
            {q.length >= 2 && <div className="mt-1 max-h-48 overflow-y-auto rounded-lg border border-slate-200">{(data?.items || []).filter((x: any) => x.id !== t.id).map((x: any) => <button key={x.id} onClick={() => add.mutate(x.id)} className="block w-full px-3 py-1.5 text-left text-sm hover:bg-slate-50"><span className="font-mono text-xs text-brand-600">{x.code}</span> {x.title}</button>)}</div>}
          </div>
        )}
      </div>
      <div>
        <h4 className="mb-2 text-sm font-semibold text-slate-700">Tasks waiting on this one</h4>
        {!t.dependents.length && <p className="text-sm text-slate-400">None.</p>}
        <ul className="space-y-1.5">{t.dependents.map((d: any) => <li key={d.id} className="flex items-center gap-2 rounded-lg border border-slate-200 px-3 py-2 text-sm"><Link to={`/tasks/${d.task.id}`} className="font-mono text-xs text-brand-600">{d.task.code}</Link><span className="flex-1 truncate">{d.task.title}</span><Badge>{d.task.statusLabel}</Badge></li>)}</ul>
      </div>
    </div>
  );
}

const ACTION_META: Record<string, { label: string; tone: any }> = {
  ACCEPTED: { label: 'Accepted', tone: 'blue' }, STARTED: { label: 'Started work', tone: 'blue' }, SUBMITTED: { label: 'Submitted for review', tone: 'violet' },
  FORWARDED_TESTING: { label: 'Forwarded to testing', tone: 'violet' }, TEST_PASSED: { label: 'Testing passed', tone: 'green' }, TEST_FAILED: { label: 'Testing failed', tone: 'red' },
  TESTING_RECALLED: { label: 'Taken back from testing', tone: 'amber' }, APPROVED_DIRECT: { label: 'Approved directly (no testing)', tone: 'green' },
  HOSTING_PENDING: { label: 'Moved to Hosting Pending', tone: 'amber' }, HOSTING_DONE: { label: 'Hosting completed', tone: 'green' },
  APPROVED: { label: 'Approved / completed', tone: 'green' }, CHANGES_REQUESTED: { label: 'Changes requested', tone: 'amber' }, REOPENED: { label: 'Reopened', tone: 'red' },
};
function ApprovalsTab({ items }: { items: any[] }) {
  if (!items.length) return <Empty title="No workflow events yet" icon={<ShieldCheck className="h-6 w-6" />} />;
  return (
    <ul className="space-y-2">
      {items.map((a) => (
        <li key={a.id} className="flex items-start gap-3 rounded-lg border border-slate-100 px-3 py-2">
          <Badge tone={ACTION_META[a.action]?.tone}>{ACTION_META[a.action]?.label || a.action}</Badge>
          <div className="flex-1 text-sm"><b className="font-medium">{a.user.name}</b>{a.comment && <span className="text-slate-600"> — {a.comment}</span>}</div>
          <span className="text-xs text-slate-400">{fmtDateTime(a.createdAt)}</span>
        </li>
      ))}
    </ul>
  );
}

function HistoryTab({ id }: { id: number }) {
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['history', id], queryFn: () => api.get(`/tasks/${id}/history`) });
  if (isLoading) return <Loading />;
  if (!data?.length) return <Empty title="No history" icon={<History className="h-6 w-6" />} />;
  const show = (v: any) => (v === null || v === undefined ? '∅' : typeof v === 'object' ? JSON.stringify(v) : String(v));
  return (
    <div className="overflow-x-auto">
      <table className="min-w-full text-sm">
        <thead><tr>{['When', 'Who', 'Action', 'Field', 'Previous', 'New', 'Reason / comment'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
        <tbody className="divide-y divide-slate-100">
          {data.map((l) => (
            <tr key={l.id}>
              <td className="td whitespace-nowrap text-xs text-slate-500">{fmtDateTime(l.createdAt)}</td>
              <td className="td whitespace-nowrap">{l.actor?.name || 'System'}</td>
              <td className="td"><Badge>{l.action.replace(/_/g, ' ').toLowerCase()}</Badge></td>
              <td className="td text-xs text-slate-500">{l.field || ''}</td>
              <td className="td max-w-[180px] break-words text-xs text-rose-600">{l.field ? show(l.oldValue) : ''}</td>
              <td className="td max-w-[220px] break-words text-xs text-emerald-700">{show(l.newValue)}</td>
              <td className="td max-w-[240px] text-xs text-slate-600">{l.reason}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
export { Field };
