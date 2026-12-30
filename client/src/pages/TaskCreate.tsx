import { useEffect, useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { PlusSquare, Pencil, Wand2, X, Paperclip } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, Field, PageHeader, UserPicker, useLookups, Loading, ErrorBox, confirmDialog } from '../components/ui';
import type { Task } from '../lib/types';
import { todayIST } from '../lib/format';

const empty = {
  title: '', description: '', projectId: '', departmentId: '', categoryId: '', assigneeId: [] as number[], memberIds: [] as number[],
  startDate: todayIST(), plannedEndDate: '', revisedEndDate: '', priority: 'MEDIUM', estimatedHours: '', status: 'NOT_STARTED', remarks: '', tags: [] as string[], dependencyIds: [] as number[], progress: 0,
};

export default function TaskCreate() {
  const { id } = useParams();
  const editing = !!id;
  const nav = useNavigate();
  const qc = useQueryClient();
  const { user } = useAuth();
  const { data: lk } = useLookups();
  const [f, setF] = useState({ ...empty });
  const [tag, setTag] = useState('');
  const [files, setFiles] = useState<File[]>([]);
  const [estTouched, setEstTouched] = useState(false);
  const [depQ, setDepQ] = useState('');
  const set = (k: string, v: any) => setF((s) => ({ ...s, [k]: v }));

  const { data: task, isLoading } = useQuery<any>({ queryKey: ['task', id], queryFn: () => api.get(`/tasks/${id}`), enabled: editing });
  useEffect(() => {
    if (!task) return;
    setF({
      title: task.title, description: task.description || '', projectId: task.projectId || '', departmentId: task.departmentId || '', categoryId: task.categoryId || '',
      assigneeId: task.assigneeId ? [task.assigneeId] : [], memberIds: (task.members || []).map((m: any) => m.id), startDate: task.startDate || '', plannedEndDate: task.plannedEndDate || '',
      revisedEndDate: task.revisedEndDate || '', priority: task.priority, estimatedHours: task.estimatedHours ?? '', status: task.status, remarks: task.remarks || '', tags: task.tags || [],
      dependencyIds: (task.dependencies || []).map((d: any) => d.task.id), progress: task.progress,
    });
    setEstTouched(true);
  }, [task]);

  // auto-estimate effort = working days × hours/day (same rule as the Excel sheet); editable
  const { data: wd } = useQuery<any>({ queryKey: ['wd', f.startDate, f.plannedEndDate], queryFn: () => api.get('/meta/working-days', { from: f.startDate, to: f.plannedEndDate }), enabled: !!f.startDate && !!f.plannedEndDate && f.plannedEndDate >= f.startDate });
  useEffect(() => { if (wd && !estTouched) set('estimatedHours', String(wd.estimatedHours)); }, [wd, estTouched]);

  const { data: depResults } = useQuery<any>({ queryKey: ['depsearch', depQ], queryFn: () => api.get('/tasks', { q: depQ, pageSize: 8, statusCategory: 'OPEN,ACTIVE,WAITING,REVIEW,TESTING,HOSTING' }), enabled: depQ.length >= 2 });
  const { data: depTasks } = useQuery<any>({ queryKey: ['deps', f.dependencyIds], queryFn: () => api.get('/tasks', { ids: f.dependencyIds.join(','), pageSize: 50, archived: 'all' }), enabled: f.dependencyIds.length > 0 });

  const applyTemplate = (tid: string) => {
    const t = lk?.templates.find((x: any) => String(x.id) === tid);
    if (!t) return;
    setF((s) => ({ ...s, title: t.title, description: t.description || '', categoryId: t.categoryId || s.categoryId, projectId: t.projectId || s.projectId, departmentId: t.departmentId || s.departmentId, priority: t.priority, estimatedHours: t.estimatedHours ?? s.estimatedHours, tags: t.tags || [] }));
    if (t.estimatedHours) setEstTouched(true);
    toast.success(`Template "${t.name}" applied`);
  };

  const save = useMutation({
    mutationFn: async () => {
      const body: any = {
        title: f.title, description: f.description || null, projectId: f.projectId || null, departmentId: f.departmentId || null, categoryId: f.categoryId || null,
        assigneeId: f.assigneeId[0] || null, memberIds: f.memberIds, startDate: f.startDate || null, plannedEndDate: f.plannedEndDate || null, revisedEndDate: f.revisedEndDate || null,
        priority: f.priority, estimatedHours: f.estimatedHours === '' ? null : Number(f.estimatedHours), remarks: f.remarks || null, tags: f.tags, dependencyIds: f.dependencyIds,
      };
      if (!editing) body.status = f.status;
      if (editing) {
        const deadlineChanged = task.plannedEndDate !== (f.plannedEndDate || null) || task.revisedEndDate !== (f.revisedEndDate || null);
        const reassigned = (task.assigneeId || null) !== (f.assigneeId[0] || null);
        if (deadlineChanged || reassigned) {
          const r = await confirmDialog({ title: deadlineChanged ? 'Deadline change' : 'Reassign task', message: 'This change will be recorded in the audit trail and the team will be notified.', reason: true, reasonLabel: 'Reason (recommended)', confirmText: 'Save changes' });
          if (!r.ok) throw new Error('cancelled');
          body.reason = r.reason;
        }
        if (f.status !== task.status) body.status = f.status;
        if (Number(f.progress) !== task.progress) body.progress = Number(f.progress);
        await api.put(`/tasks/${id}`, body);
        if (files.length) { const fd = new FormData(); files.forEach((x) => fd.append('files', x)); await api.post(`/tasks/${id}/attachments`, fd); }
        return { id: Number(id) };
      }
      const t = await api.post('/tasks', body);
      if (files.length) { const fd = new FormData(); files.forEach((x) => fd.append('files', x)); await api.post(`/tasks/${t.id}/attachments`, fd); }
      return t;
    },
    onSuccess: (t: any) => {
      qc.invalidateQueries({ queryKey: ['tasks'] }); qc.invalidateQueries({ queryKey: ['task'] });
      toast.success(editing ? 'Task updated' : `Task ${t.code} created and assigned`);
      nav(`/tasks/${t.id}`);
    },
    onError: (e: any) => { if (e.message !== 'cancelled') toast.error(e.message); },
  });

  const statuses = useMemo(() => (lk?.statuses || []).filter((s) => s.active && (s.category !== 'TESTING' || s.key === task?.status)), [lk, task?.status]);
  if (editing && isLoading) return <Loading />;
  const submit = (e: React.FormEvent) => { e.preventDefault(); save.mutate(); };
  const addTag = () => { const t = tag.trim(); if (t && !f.tags.includes(t)) set('tags', [...f.tags, t]); setTag(''); };

  return (
    <form onSubmit={submit}>
      <PageHeader icon={editing ? <Pencil className="h-5 w-5" /> : <PlusSquare className="h-5 w-5" />}
        title={editing ? `Edit ${task?.code}` : 'Create task'} subtitle={editing ? task?.title : 'Task ID is generated automatically (TASK-001, TASK-002 …)'}
        actions={<>
          {!editing && !!lk?.templates.length && (
            <select className="input w-auto" defaultValue="" onChange={(e) => applyTemplate(e.target.value)}>
              <option value="" disabled>Use a template…</option>
              {lk.templates.map((t: any) => <option key={t.id} value={t.id}>{t.name}</option>)}
            </select>
          )}
          <button type="button" className="btn-secondary" onClick={() => nav(-1)}>Cancel</button>
          <button className="btn-primary" disabled={save.isPending}>{save.isPending ? 'Saving…' : editing ? 'Save changes' : 'Create & assign'}</button>
        </>} />
      <div className="grid gap-4 lg:grid-cols-3">
        <div className="space-y-4 lg:col-span-2">
          <Card title="Task details">
            <div className="grid gap-4">
              <Field label="Task title" required><input className="input" value={f.title} onChange={(e) => set('title', e.target.value)} placeholder="e.g. API Integration – Dedupe API" required minLength={3} /></Field>
              <Field label="Task description"><textarea className="input min-h-[120px]" value={f.description} onChange={(e) => set('description', e.target.value)} placeholder="Scope, acceptance criteria, links…" /></Field>
              <div className="grid gap-4 sm:grid-cols-3">
                <Field label="Project / Client"><select className="input" value={f.projectId} onChange={(e) => set('projectId', e.target.value)}><option value="">—</option>{lk?.projects.filter((p) => p.active || String(p.id) === String(f.projectId)).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></Field>
                <Field label="Department"><select className="input" value={f.departmentId} onChange={(e) => set('departmentId', e.target.value)}><option value="">—</option>{lk?.departments.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></Field>
                <Field label="Task category"><select className="input" value={f.categoryId} onChange={(e) => set('categoryId', e.target.value)}><option value="">—</option>{lk?.categories.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></Field>
              </div>
              <Field label="Remarks"><textarea className="input min-h-[70px]" value={f.remarks} onChange={(e) => set('remarks', e.target.value)} /></Field>
              <Field label="Tags">
                <div className="flex flex-wrap items-center gap-1.5 rounded-lg border border-slate-300 px-2 py-1.5">
                  {f.tags.map((t) => <span key={t} className="chip bg-slate-100 text-slate-700">{t}<button type="button" onClick={() => set('tags', f.tags.filter((x) => x !== t))}><X className="h-3 w-3" /></button></span>)}
                  <input className="min-w-[120px] flex-1 py-0.5 text-sm outline-none" value={tag} onChange={(e) => setTag(e.target.value)} onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ',') { e.preventDefault(); addTag(); } }} onBlur={addTag} placeholder="Type and press Enter" />
                </div>
              </Field>
            </div>
          </Card>
          <Card title="Dependencies & attachments">
            <div className="grid gap-4">
              <Field label="Depends on (blocked until these are done)">
                <div className="space-y-2">
                  <div className="flex flex-wrap gap-1.5">
                    {(depTasks?.items || []).map((t: Task) => <span key={t.id} className="chip bg-amber-50 text-amber-800 ring-1 ring-amber-200">{t.code} {t.title.slice(0, 40)}<button type="button" onClick={() => set('dependencyIds', f.dependencyIds.filter((x) => x !== t.id))}><X className="h-3 w-3" /></button></span>)}
                  </div>
                  <input className="input" value={depQ} onChange={(e) => setDepQ(e.target.value)} placeholder="Search a task by ID or title to add as dependency…" />
                  {depQ.length >= 2 && (
                    <div className="max-h-48 overflow-y-auto rounded-lg border border-slate-200">
                      {(depResults?.items || []).filter((t: Task) => String(t.id) !== id && !f.dependencyIds.includes(t.id)).map((t: Task) => (
                        <button type="button" key={t.id} onClick={() => { set('dependencyIds', [...f.dependencyIds, t.id]); setDepQ(''); }} className="block w-full px-3 py-1.5 text-left text-sm hover:bg-slate-50"><span className="font-mono text-xs text-brand-600">{t.code}</span> {t.title}</button>
                      ))}
                    </div>
                  )}
                </div>
              </Field>
              <Field label="Attachments" hint="Images, PDF, Office documents, text, zip — max 15 MB each">
                <label className="flex cursor-pointer items-center gap-2 rounded-lg border border-dashed border-slate-300 px-3 py-3 text-sm text-slate-500 hover:bg-slate-50">
                  <Paperclip className="h-4 w-4" />{files.length ? `${files.length} file(s) selected` : 'Choose files…'}
                  <input type="file" multiple className="hidden" onChange={(e) => setFiles(Array.from(e.target.files || []))} />
                </label>
                {!!files.length && <ul className="mt-1 text-xs text-slate-500">{files.map((x) => <li key={x.name}>• {x.name}</li>)}</ul>}
              </Field>
            </div>
          </Card>
        </div>
        <div className="space-y-4">
          <Card title="Assignment">
            <div className="grid gap-4">
              <Field label="Assigned employee" required><UserPicker value={f.assigneeId} onChange={(v) => set('assigneeId', v)} placeholder="Select employee" /></Field>
              <Field label="Additional team members"><UserPicker multiple value={f.memberIds} onChange={(v) => set('memberIds', v)} exclude={f.assigneeId} placeholder="Optional" /></Field>
              <Field label="Created by"><input className="input" disabled value={editing ? task?.createdBy?.name || '—' : user?.name} /></Field>
            </div>
          </Card>
          <Card title="Schedule & effort">
            <div className="grid gap-4">
              <div className="grid grid-cols-2 gap-3">
                <Field label="Start date" required><input type="date" className="input" value={f.startDate} onChange={(e) => set('startDate', e.target.value)} required /></Field>
                <Field label="Planned end date" hint="Optional – leave empty if the deadline is not fixed yet"><input type="date" className="input" value={f.plannedEndDate} min={f.startDate} onChange={(e) => set('plannedEndDate', e.target.value)} /></Field>
              </div>
              <Field label="Revised end date" hint="Use when the deadline is extended; delay is still measured from the planned end date"><input type="date" className="input" value={f.revisedEndDate} min={f.startDate} onChange={(e) => set('revisedEndDate', e.target.value)} /></Field>
              <div className="grid grid-cols-2 gap-3">
                <Field label="Priority" required>
                  <select className="input" value={f.priority} onChange={(e) => set('priority', e.target.value)}>{['CRITICAL', 'HIGH', 'MEDIUM', 'LOW'].map((p) => <option key={p} value={p}>{p[0] + p.slice(1).toLowerCase()}</option>)}</select>
                </Field>
                <Field label="Estimated hours" hint={wd ? `${wd.days} working day(s) × ${wd.hoursPerDay}h` : undefined}>
                  <div className="relative">
                    <input type="number" step="0.5" min="0" className="input pr-8" value={f.estimatedHours} onChange={(e) => { setEstTouched(true); set('estimatedHours', e.target.value); }} />
                    {wd && <button type="button" title="Recalculate from dates" className="absolute right-2 top-1/2 -translate-y-1/2 text-slate-400 hover:text-brand-600" onClick={() => { setEstTouched(false); set('estimatedHours', String(wd.estimatedHours)); }}><Wand2 className="h-4 w-4" /></button>}
                  </div>
                </Field>
              </div>
              <Field label="Status">
                <select className="input" value={f.status} onChange={(e) => set('status', e.target.value)}>{statuses.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}</select>
              </Field>
              {editing && <Field label={`Completion % (${f.progress}%)`}><input type="range" min={0} max={100} step={5} value={f.progress} onChange={(e) => set('progress', Number(e.target.value))} className="w-full accent-brand-600" /></Field>}
            </div>
          </Card>
          <ErrorBox error={save.error && (save.error as any).message !== 'cancelled' ? save.error : null} />
        </div>
      </div>
    </form>
  );
}
