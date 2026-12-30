import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { Paperclip, Clock } from 'lucide-react';
import { api } from '../lib/api';
import { Field, Modal, useDirectory, useLookups } from './ui';
import { useAuth } from '../context/AuthContext';
import { todayIST, addDays, fmtHours } from '../lib/format';
import type { Task } from '../lib/types';

/** Reviewer sends a task under review to any active user for testing (or picks another tester while testing is pending). */
export function ForwardTestingModal({ task, onClose }: { task: Task | null; onClose: () => void }) {
  const qc = useQueryClient();
  const { data: people } = useDirectory();
  const [tester, setTester] = useState('');
  const [note, setNote] = useState('');
  const change = task?.statusCategory === 'TESTING';
  useEffect(() => { setNote(''); setTester(!change && task?.testerId ? String(task.testerId) : ''); }, [task?.id, change]);
  const m = useMutation({
    mutationFn: () => api.post(`/tasks/${task!.id}/forward-testing`, { testerId: Number(tester), comment: note.trim() || undefined }),
    onSuccess: () => {
      toast.success(`Forwarded to ${people?.find((p) => String(p.id) === tester)?.name || 'the tester'} for testing`);
      ['tasks', 'task', 'dashboard', 'history'].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
      onClose();
    },
    onError: (e: any) => toast.error(e.message),
  });
  if (!task) return null;
  return (
    <Modal open onClose={onClose} size="sm" title={<>{change ? 'Change tester' : 'Forward to testing'} · <span className="font-mono text-brand-600">{task.code}</span></>} subtitle={task.title}
      footer={<><button className="btn-secondary" onClick={onClose}>Cancel</button><button className="btn-primary" disabled={!tester || m.isPending} onClick={() => m.mutate()}>{m.isPending ? 'Forwarding…' : 'Forward to testing'}</button></>}>
      <div className="space-y-3">
        <Field label="Who will test it?" required>
          <select className="input" value={tester} onChange={(e) => setTester(e.target.value)}>
            <option value="">Select a user…</option>
            {people?.filter((p) => !change || p.id !== task.testerId).map((p) => <option key={p.id} value={p.id}>{p.name}{p.designation ? ` – ${p.designation}` : ''}</option>)}
          </select>
        </Field>
        <Field label="What should be tested? (optional)"><textarea className="input min-h-[80px]" value={note} onChange={(e) => setNote(e.target.value)} /></Field>
        <p className="rounded-lg bg-violet-50 px-3 py-2 text-xs text-violet-800">The task leaves the Under Review queue and appears in Testing Pending under this user's name. It comes back to Under Review with the test result.</p>
      </div>
    </Modal>
  );
}

/** Daily progress update — creates a new historical record every time. */
export function UpdateProgressModal({ task, open, onClose }: { task: Task | null; open: boolean; onClose: () => void }) {
  const qc = useQueryClient();
  const { data: lk } = useLookups();
  const { isManager } = useAuth();
  const [f, setF] = useState<any>({});
  const [files, setFiles] = useState<File[]>([]);
  const today = todayIST();
  const { data: timeToday } = useQuery<any[]>({ queryKey: ['time-today', task?.id, f.updateDate], queryFn: () => api.get('/time/entries', { taskId: task!.id }), enabled: open && !!task });
  const loggedToday = (timeToday || []).filter((e) => e.entryDate === (f.updateDate || today) && e.approval !== 'REJECTED').reduce((s, e) => s + e.hours, 0);
  useEffect(() => {
    if (open && task) {
      setF({ updateDate: today, summary: '', workCompleted: '', remainingWork: '', progress: task.progress, hoursSpent: '', status: task.statusCategory === 'OPEN' ? 'IN_PROGRESS' : task.status, blockers: '', blockerType: '', expectedCompletionDate: task.revisedEndDate || task.plannedEndDate || '', nextDayPlan: '' });
      setFiles([]);
    }
  }, [open, task]);
  useEffect(() => { if (open && loggedToday && f.hoursSpent === '') setF((s: any) => ({ ...s, hoursSpent: String(Math.round(loggedToday * 100) / 100) })); }, [loggedToday, open]);
  const set = (k: string, v: any) => setF((s: any) => ({ ...s, [k]: v }));
  const m = useMutation({
    mutationFn: () => {
      const fd = new FormData();
      Object.entries(f).forEach(([k, v]) => fd.append(k, v === null || v === undefined ? '' : String(v)));
      if (f.hoursSpent === '') fd.set('hoursSpent', '0');
      files.forEach((x) => fd.append('files', x));
      return api.post(`/tasks/${task!.id}/updates`, fd);
    },
    onSuccess: (r: any) => {
      toast.success(r?.submittedForReview ? 'Update saved – task sent to your manager for approval' : 'Progress update saved');
      ['tasks', 'task', 'updates', 'my-status', 'dashboard', 'task-updates', 'time'].forEach((k) => qc.invalidateQueries({ queryKey: [k] }));
      onClose();
    },
    onError: (e: any) => toast.error(e.message),
  });
  if (!task) return null;
  // employees: no closing statuses; "Completed" is offered and the server turns it into a review submission
  const statuses = (lk?.statuses || []).filter((s) => s.active && (s.category !== 'TESTING' || s.key === task.status) && (isManager || s.category !== 'CLOSED'))
    .map((s) => (!isManager && s.category === 'DONE' ? { ...s, label: `${s.label} (send for approval)` } : s));
  return (
    <Modal open={open} onClose={onClose} size="lg" title={<>Update progress · <span className="font-mono text-brand-600">{task.code}</span></>} subtitle={task.title}
      footer={<><button className="btn-secondary" onClick={onClose}>Cancel</button><button className="btn-primary" disabled={m.isPending || !f.summary?.trim()} onClick={() => m.mutate()}>{m.isPending ? 'Saving…' : 'Save update'}</button></>}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Update date" hint="Today, or a recent day you missed"><input type="date" className="input" value={f.updateDate || ''} max={today} min={isManager ? undefined : addDays(today, -2)} onChange={(e) => set('updateDate', e.target.value)} /></Field>
        <Field label="Current status" required>
          <select className="input" value={f.status || ''} onChange={(e) => set('status', e.target.value)}>{statuses.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}</select>
        </Field>
        <Field label="Today's work summary" required className="sm:col-span-2"><textarea className="input min-h-[70px]" value={f.summary || ''} onChange={(e) => set('summary', e.target.value)} placeholder="e.g. Completed API authentication and request validation" /></Field>
        <Field label="Work completed today"><textarea className="input min-h-[64px]" value={f.workCompleted || ''} onChange={(e) => set('workCompleted', e.target.value)} /></Field>
        <Field label="Remaining work"><textarea className="input min-h-[64px]" value={f.remainingWork || ''} onChange={(e) => set('remainingWork', e.target.value)} /></Field>
        <Field label={`Current completion: ${f.progress ?? 0}%`} className="sm:col-span-2">
          <input type="range" min={0} max={100} step={5} value={f.progress ?? 0} onChange={(e) => set('progress', Number(e.target.value))} className="w-full accent-brand-600" />
        </Field>
        <Field label="Total hours spent on this task today" hint={loggedToday ? <span className="flex items-center gap-1"><Clock className="h-3 w-3" />Timer/manual already logged {fmtHours(loggedToday)} — only the difference is added</span> : 'Hours are added to your timesheet'}>
          <input type="number" min={0} max={24} step={0.25} className="input" value={f.hoursSpent ?? ''} onChange={(e) => set('hoursSpent', e.target.value)} />
        </Field>
        <Field label="Expected completion date"><input type="date" className="input" value={f.expectedCompletionDate || ''} onChange={(e) => set('expectedCompletionDate', e.target.value)} /></Field>
        <Field label="Blockers / dependencies"><textarea className="input min-h-[64px]" value={f.blockers || ''} onChange={(e) => set('blockers', e.target.value)} placeholder="What is stopping you?" /></Field>
        <Field label="Blocker type">
          <select className="input" value={f.blockerType || ''} onChange={(e) => set('blockerType', e.target.value)}>
            <option value="">—</option><option value="CLIENT">Client</option><option value="BANK">Bank</option><option value="INTERNAL">Internal team</option><option value="TECHNICAL">Technical</option><option value="OTHER">Other</option>
          </select>
        </Field>
        <Field label="Plan for tomorrow" className="sm:col-span-2"><textarea className="input min-h-[56px]" value={f.nextDayPlan || ''} onChange={(e) => set('nextDayPlan', e.target.value)} /></Field>
        <Field label="Supporting attachments" className="sm:col-span-2">
          <label className="flex cursor-pointer items-center gap-2 rounded-lg border border-dashed border-slate-300 px-3 py-2.5 text-sm text-slate-500 hover:bg-slate-50">
            <Paperclip className="h-4 w-4" />{files.length ? files.map((x) => x.name).join(', ') : 'Attach screenshots or documents…'}
            <input type="file" multiple className="hidden" onChange={(e) => setFiles(Array.from(e.target.files || []))} />
          </label>
        </Field>
      </div>
      {f.status && ['REVIEW', ...(isManager ? [] : ['DONE'])].includes(lk?.statuses.find((s) => s.key === f.status)?.category || '') && <p className="mt-3 rounded-lg bg-cyan-50 px-3 py-2 text-xs text-cyan-800">This submits the task to your manager for approval (progress 100%). It shows as Completed once the manager approves it.</p>}
    </Modal>
  );
}

export function ManualTimeModal({ task, open, onClose }: { task: Task | null; open: boolean; onClose: () => void }) {
  const qc = useQueryClient();
  const [f, setF] = useState({ date: todayIST(), hours: '', note: '' });
  useEffect(() => { if (open) setF({ date: todayIST(), hours: '', note: '' }); }, [open]);
  const m = useMutation({
    mutationFn: () => api.post('/time/manual', { taskId: task!.id, date: f.date, hours: Number(f.hours), note: f.note }),
    onSuccess: (e: any) => { toast.success(e.approval === 'PENDING' ? 'Time entry submitted for approval' : 'Time logged'); ['tasks', 'task', 'time'].forEach((k) => qc.invalidateQueries({ queryKey: [k] })); onClose(); },
    onError: (e: any) => toast.error(e.message),
  });
  if (!task) return null;
  return (
    <Modal open={open} onClose={onClose} size="sm" title="Manual time entry" subtitle={`${task.code} · ${task.title}`}
      footer={<><button className="btn-secondary" onClick={onClose}>Cancel</button><button className="btn-primary" disabled={m.isPending} onClick={() => m.mutate()}>Log time</button></>}>
      <div className="grid gap-3">
        <div className="grid grid-cols-2 gap-3">
          <Field label="Date"><input type="date" max={todayIST()} className="input" value={f.date} onChange={(e) => setF({ ...f, date: e.target.value })} /></Field>
          <Field label="Hours"><input type="number" min={0.25} max={16} step={0.25} className="input" value={f.hours} onChange={(e) => setF({ ...f, hours: e.target.value })} /></Field>
        </div>
        <Field label="What did you work on?" required><textarea className="input min-h-[70px]" value={f.note} onChange={(e) => setF({ ...f, note: e.target.value })} /></Field>
        <p className="text-xs text-slate-500">Manual entries may need manager approval before counting toward actual hours.</p>
      </div>
    </Modal>
  );
}
