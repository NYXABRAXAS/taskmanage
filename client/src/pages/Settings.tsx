import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { Settings as SettingsIcon, Plus, Trash2, Upload, CheckCircle2, AlertTriangle, Save, Mail, Send } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Empty, Badge, Tabs, Field, Modal, StatusBadge, confirmDialog, useLookups, useDirectory, UserPicker, cx } from '../components/ui';
import { fmtDate, fmtDateTime, PRIORITY_META, todayIST } from '../lib/format';

type T = 'general' | 'whatsapp' | 'email' | 'holidays' | 'statuses' | 'masters' | 'templates' | 'recurring' | 'import';
const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
const err = (e: any) => toast.error(e?.message || 'Something went wrong');

export default function Settings() {
  const [tab, setTab] = useState<T>('general');
  return (
    <div>
      <PageHeader icon={<SettingsIcon className="h-5 w-5" />} title="Settings" subtitle="Company configuration, working calendar, statuses, masters, templates and Excel import." />
      <Tabs value={tab} onChange={setTab} className="mb-4" tabs={[
        { value: 'general', label: 'General' }, { value: 'whatsapp', label: 'WhatsApp' }, { value: 'email', label: 'Email report' }, { value: 'holidays', label: 'Holidays' }, { value: 'statuses', label: 'Statuses' },
        { value: 'masters', label: 'Departments & projects' }, { value: 'templates', label: 'Templates' }, { value: 'recurring', label: 'Recurring tasks' }, { value: 'import', label: 'Excel import' },
      ]} />
      {(tab === 'general' || tab === 'whatsapp') && <GeneralSettings section={tab} />}
      {tab === 'email' && <EmailReport />}
      {tab === 'holidays' && <Holidays />}
      {tab === 'statuses' && <Statuses />}
      {tab === 'masters' && <Masters />}
      {tab === 'templates' && <Templates />}
      {tab === 'recurring' && <Recurring />}
      {tab === 'import' && <ExcelImport />}
    </div>
  );
}

/* ---------------- general + whatsapp ---------------- */
function GeneralSettings({ section }: { section: 'general' | 'whatsapp' }) {
  const qc = useQueryClient(); const { refresh } = useAuth() as any;
  const { data, isLoading } = useQuery<any>({ queryKey: ['settings'], queryFn: () => api.get('/meta/settings') });
  const [f, setF] = useState<any>(null); const [busy, setBusy] = useState(false);
  useEffect(() => { if (data) setF(data); }, [data]);
  if (isLoading || !f) return <Loading />;
  const set = (k: string, v: any) => setF({ ...f, [k]: v });
  const save = async () => {
    setBusy(true);
    try { const s = await api.put('/meta/settings', f); qc.setQueryData(['settings'], s); refresh?.(); toast.success('Settings saved'); } catch (e) { err(e); } finally { setBusy(false); }
  };
  const chk = (k: string, label: string, hint?: string) => (
    <label className="flex items-start gap-2 text-sm"><input type="checkbox" className="mt-0.5 h-4 w-4 rounded border-slate-300 text-brand-600" checked={!!f[k]} onChange={(e) => set(k, e.target.checked)} /><span><span className="font-medium text-slate-700">{label}</span>{hint && <span className="block text-xs text-slate-500">{hint}</span>}</span></label>
  );
  return (
    <Card actions={<button className="btn-primary" disabled={busy} onClick={save}><Save className="h-4 w-4" />Save</button>}>
      {section === 'general' ? (
        <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
          <Field label="Company name"><input className="input" value={f.companyName} onChange={(e) => set('companyName', e.target.value)} /></Field>
          <Field label="Short name (report header)"><input className="input" value={f.companyShortName} onChange={(e) => set('companyShortName', e.target.value)} /></Field>
          <Field label="Working hours per day" hint="Used for auto-estimate (working days × hours)."><input type="number" step="0.5" className="input" value={f.hoursPerDay} onChange={(e) => set('hoursPerDay', Number(e.target.value))} /></Field>
          <Field label="Workday start"><input type="time" className="input" value={f.workdayStart} onChange={(e) => set('workdayStart', e.target.value)} /></Field>
          <Field label="Workday end"><input type="time" className="input" value={f.workdayEnd} onChange={(e) => set('workdayEnd', e.target.value)} /></Field>
          <Field label="Daily summary notification time"><input type="time" className="input" value={f.dailySummaryTime} onChange={(e) => set('dailySummaryTime', e.target.value)} /></Field>
          <Field label="Weekend days" className="md:col-span-2 xl:col-span-3">
            <div className="flex flex-wrap gap-2">{DAYS.map((d, i) => {
              const on = f.weekendDays.includes(i);
              return <button key={d} type="button" onClick={() => set('weekendDays', on ? f.weekendDays.filter((x: number) => x !== i) : [...f.weekendDays, i].sort())} className={cx('rounded-lg border px-3 py-1.5 text-sm', on ? 'border-brand-500 bg-brand-50 text-brand-700' : 'border-slate-200 text-slate-600 hover:bg-slate-50')}>{d}</button>;
            })}</div>
          </Field>
          <Field label="Deadline reminder (days before)"><input type="number" className="input" value={f.deadlineReminderDays} onChange={(e) => set('deadlineReminderDays', Number(e.target.value))} /></Field>
          <Field label="Flag no-update after (days)"><input type="number" className="input" value={f.staleUpdateDays} onChange={(e) => set('staleUpdateDays', Number(e.target.value))} /></Field>
          <Field label="Daily update backdating allowed (days)"><input type="number" className="input" value={f.maxUpdateBackdateDays} onChange={(e) => set('maxUpdateBackdateDays', Number(e.target.value))} /></Field>
          <div className="space-y-3 md:col-span-2 xl:col-span-3">
            {chk('allowEmployeeManualTime', 'Allow employees to add manual time entries', 'When off, only managers can add manual time.')}
            {chk('manualTimeNeedsApproval', 'Manual time entries by employees need manager approval')}
          </div>
        </div>
      ) : (
        <div className="grid gap-4 md:grid-cols-2">
          <Field label="Management WhatsApp number" hint="Digits with country code, no +, e.g. 919876543210. Used for the “Share to management” button."><input className="input" value={f.whatsappManagementNumber} onChange={(e) => set('whatsappManagementNumber', e.target.value.replace(/[^0-9+]/g, ''))} /></Field>
          <Field label="WhatsApp group invite link" hint="https://chat.whatsapp.com/… — opens the group so you can paste the copied report."><input className="input" value={f.whatsappGroupLink} onChange={(e) => set('whatsappGroupLink', e.target.value)} /></Field>
          <div className="md:col-span-2">{chk('whatsappBusinessEnabled', 'WhatsApp Business API integration is configured', 'Leave off unless an approved WhatsApp Business API provider is connected. With it off, the portal only prepares the message and opens WhatsApp — it never claims to post into a group automatically.')}</div>
          <div className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-xs text-amber-800 md:col-span-2">WhatsApp does not allow regular accounts to post into a group through a link. The Daily Report page copies the text and opens WhatsApp (wa.me / web.whatsapp.com) so a person can send it.</div>
        </div>
      )}
    </Card>
  );
}

/* ---------------- holidays ---------------- */
function Holidays() {
  const qc = useQueryClient();
  const [year, setYear] = useState(Number(todayIST().slice(0, 4)));
  const [date, setDate] = useState(''); const [name, setName] = useState('');
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['holidays', year], queryFn: () => api.get('/meta/holidays', { year }) });
  const add = async () => {
    try { await api.post('/meta/holidays', { date, name }); setDate(''); setName(''); qc.invalidateQueries({ queryKey: ['holidays'] }); toast.success('Holiday saved'); } catch (e) { err(e); }
  };
  const del = async (h: any) => {
    if (!(await confirmDialog({ title: `Remove holiday "${h.name}"?`, confirmText: 'Remove', danger: true })).ok) return;
    try { await api.del(`/meta/holidays/${h.id}`); qc.invalidateQueries({ queryKey: ['holidays'] }); } catch (e) { err(e); }
  };
  return (
    <Card title="Holiday calendar" subtitle="Holidays are excluded from working-day, estimate and delay calculations." actions={<select className="input w-28" value={year} onChange={(e) => setYear(Number(e.target.value))}>{[year - 1, year, year + 1].map((y) => <option key={y}>{y}</option>)}</select>}>
      <div className="mb-4 flex flex-wrap items-end gap-2">
        <label className="text-xs text-slate-500">Date<input type="date" className="input mt-0.5" value={date} onChange={(e) => setDate(e.target.value)} /></label>
        <label className="flex-1 text-xs text-slate-500">Name<input className="input mt-0.5" value={name} onChange={(e) => setName(e.target.value)} placeholder="e.g. Diwali" /></label>
        <button className="btn-primary" disabled={!date || name.trim().length < 2} onClick={add}><Plus className="h-4 w-4" />Add</button>
      </div>
      {isLoading ? <Loading /> : !data?.length ? <Empty title={`No holidays for ${year}`} /> : (
        <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200">{data.map((h) => (
          <li key={h.id} className="flex items-center justify-between px-3 py-2 text-sm"><span><b className="font-medium">{fmtDate(h.date)}</b> <span className="text-slate-500">· {DAYS[new Date(`${h.date}T00:00:00Z`).getUTCDay()]}</span> — {h.name}</span><button className="btn-ghost text-rose-600" onClick={() => del(h)}><Trash2 className="h-4 w-4" /></button></li>
        ))}</ul>
      )}
    </Card>
  );
}

/* ---------------- statuses ---------------- */
const CATS = ['OPEN', 'ACTIVE', 'WAITING', 'REVIEW', 'DONE', 'CLOSED'];
function Statuses() {
  const qc = useQueryClient(); const { data: lk, isLoading } = useLookups();
  const [edit, setEdit] = useState<any>(null);
  const save = async () => {
    try {
      const body = { label: edit.label, category: edit.category, color: edit.color, sortOrder: Number(edit.sortOrder), active: edit.active };
      if (edit.id) await api.put(`/meta/statuses/${edit.id}`, body); else await api.post('/meta/statuses', body);
      setEdit(null); qc.invalidateQueries({ queryKey: ['lookups'] }); toast.success('Status saved');
    } catch (e) { err(e); }
  };
  return (
    <Card title="Task statuses" subtitle="Category drives the logic (DONE counts as completed, WAITING as on hold, etc.). System statuses can be renamed and recoloured but not removed." bodyClass="p-0"
      actions={<button className="btn-primary" onClick={() => setEdit({ label: '', category: 'ACTIVE', color: '#64748b', sortOrder: 50, active: true })}><Plus className="h-4 w-4" />Add status</button>}>
      {isLoading ? <Loading /> : (
        <table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Status', 'Key', 'Category', 'Order', 'Type', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{lk?.statuses.map((s) => (
            <tr key={s.id} className={cx(!s.active && 'opacity-50')}><td className="td"><StatusBadge label={s.label} color={s.color} /></td><td className="td font-mono text-xs text-slate-500">{s.key}</td><td className="td"><Badge>{s.category}</Badge></td><td className="td">{s.sortOrder}</td>
              <td className="td text-xs text-slate-500">{s.isSystem ? 'System' : 'Custom'}{!s.active && ' · disabled'}</td><td className="td text-right"><button className="btn-ghost" onClick={() => setEdit({ ...s })}>Edit</button></td></tr>
          ))}</tbody></table>
      )}
      <Modal open={!!edit} onClose={() => setEdit(null)} title={edit?.id ? 'Edit status' : 'New status'} size="sm" footer={<><button className="btn-secondary" onClick={() => setEdit(null)}>Cancel</button><button className="btn-primary" onClick={save}>Save</button></>}>
        {edit && <div className="space-y-3">
          <Field label="Label" required><input className="input" value={edit.label} onChange={(e) => setEdit({ ...edit, label: e.target.value })} /></Field>
          <Field label="Category" hint={edit.isSystem ? 'Category of system statuses is fixed.' : undefined}><select className="input" disabled={edit.isSystem} value={edit.category} onChange={(e) => setEdit({ ...edit, category: e.target.value })}>{[...CATS, ...(['TESTING', 'HOSTING'].includes(edit.category) ? [edit.category] : [])].map((c) => <option key={c}>{c}</option>)}</select></Field>
          <div className="grid grid-cols-2 gap-3">
            <Field label="Colour"><input type="color" className="input h-10 p-1" value={edit.color} onChange={(e) => setEdit({ ...edit, color: e.target.value })} /></Field>
            <Field label="Sort order"><input type="number" className="input" value={edit.sortOrder} onChange={(e) => setEdit({ ...edit, sortOrder: e.target.value })} /></Field>
          </div>
          {!edit.isSystem && <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={edit.active} onChange={(e) => setEdit({ ...edit, active: e.target.checked })} />Active</label>}
        </div>}
      </Modal>
    </Card>
  );
}

/* ---------------- departments / projects / categories ---------------- */
function Masters() {
  const { data: lk, isLoading } = useLookups();
  if (isLoading || !lk) return <Loading />;
  return (
    <div className="grid gap-4 xl:grid-cols-3">
      <MasterList title="Departments" path="departments" rows={lk.departments} extra={{ key: 'code', label: 'Code' }} />
      <MasterList title="Projects / clients" path="projects" rows={lk.projects} extra={{ key: 'client', label: 'Client' }} />
      <MasterList title="Task categories" path="categories" rows={lk.categories} />
    </div>
  );
}
function MasterList({ title, path, rows, extra }: { title: string; path: string; rows: any[]; extra?: { key: string; label: string } }) {
  const qc = useQueryClient();
  const [name, setName] = useState(''); const [ex, setEx] = useState('');
  const inv = () => qc.invalidateQueries({ queryKey: ['lookups'] });
  const add = async () => { try { await api.post(`/meta/${path}`, { name, ...(extra && ex ? { [extra.key]: ex } : {}) }); setName(''); setEx(''); inv(); } catch (e) { err(e); } };
  const toggle = async (r: any) => { try { await api.put(`/meta/${path}/${r.id}`, { active: !r.active }); inv(); } catch (e) { err(e); } };
  const rename = async (r: any) => {
    const n = window.prompt(`Rename "${r.name}"`, r.name);
    if (!n || n.trim() === r.name) return;
    try { await api.put(`/meta/${path}/${r.id}`, { name: n.trim() }); inv(); } catch (e) { err(e); }
  };
  return (
    <Card title={title} bodyClass="p-0">
      <div className="flex gap-2 border-b border-slate-100 p-3">
        <input className="input" placeholder="Name" value={name} onChange={(e) => setName(e.target.value)} />
        {extra && <input className="input w-28" placeholder={extra.label} value={ex} onChange={(e) => setEx(e.target.value)} />}
        <button className="btn-primary" disabled={name.trim().length < 2} onClick={add}><Plus className="h-4 w-4" /></button>
      </div>
      <ul className="max-h-[420px] divide-y divide-slate-100 overflow-auto">{rows.map((r) => (
        <li key={r.id} className={cx('flex items-center justify-between gap-2 px-3 py-2 text-sm', r.active === false && 'opacity-50')}>
          <button className="text-left hover:text-brand-700" onClick={() => rename(r)}>{r.name}{extra && r[extra.key] && <span className="ml-1 text-xs text-slate-400">· {r[extra.key]}</span>}</button>
          <button className="btn-ghost text-xs" onClick={() => toggle(r)}>{r.active === false ? 'Enable' : 'Disable'}</button>
        </li>
      ))}</ul>
    </Card>
  );
}

/* ---------------- templates ---------------- */
function Templates() {
  const qc = useQueryClient(); const { data: lk, isLoading } = useLookups();
  const [edit, setEdit] = useState<any>(null);
  const save = async () => {
    try {
      const body = { name: edit.name, title: edit.title, description: edit.description || null, categoryId: edit.categoryId || null, projectId: edit.projectId || null, departmentId: edit.departmentId || null, priority: edit.priority, estimatedHours: edit.estimatedHours === '' || edit.estimatedHours == null ? null : Number(edit.estimatedHours), tags: String(edit.tagsText || '').split(',').map((s) => s.trim()).filter(Boolean) };
      if (edit.id) await api.put(`/meta/templates/${edit.id}`, body); else await api.post('/meta/templates', body);
      setEdit(null); qc.invalidateQueries({ queryKey: ['lookups'] }); toast.success('Template saved');
    } catch (e) { err(e); }
  };
  const disable = async (t: any) => {
    if (!(await confirmDialog({ title: `Disable template "${t.name}"?`, confirmText: 'Disable', danger: true })).ok) return;
    try { await api.del(`/meta/templates/${t.id}`); qc.invalidateQueries({ queryKey: ['lookups'] }); } catch (e) { err(e); }
  };
  const sel = (k: string, rows: any[] = []) => <select className="input" value={edit[k] || ''} onChange={(e) => setEdit({ ...edit, [k]: e.target.value ? Number(e.target.value) : null })}><option value="">—</option>{rows.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}</select>;
  return (
    <Card title="Task templates" subtitle="Reusable presets offered on the Create Task screen." bodyClass="p-0" actions={<button className="btn-primary" onClick={() => setEdit({ name: '', title: '', priority: 'MEDIUM', tagsText: '' })}><Plus className="h-4 w-4" />New template</button>}>
      {isLoading ? <Loading /> : !lk?.templates.length ? <Empty title="No templates yet" /> : (
        <table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Template', 'Task title', 'Priority', 'Est. hours', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{lk.templates.map((t: any) => (
            <tr key={t.id}><td className="td font-medium">{t.name}</td><td className="td">{t.title}</td><td className="td">{PRIORITY_META[t.priority]?.label}</td><td className="td">{t.estimatedHours ?? '—'}</td>
              <td className="td whitespace-nowrap text-right"><button className="btn-ghost" onClick={() => setEdit({ ...t, tagsText: (t.tags || []).join(', ') })}>Edit</button><button className="btn-ghost text-rose-600" onClick={() => disable(t)}><Trash2 className="h-4 w-4" /></button></td></tr>
          ))}</tbody></table>
      )}
      <Modal open={!!edit} onClose={() => setEdit(null)} title={edit?.id ? 'Edit template' : 'New template'} size="lg" footer={<><button className="btn-secondary" onClick={() => setEdit(null)}>Cancel</button><button className="btn-primary" onClick={save}>Save</button></>}>
        {edit && <div className="grid gap-3 md:grid-cols-2">
          <Field label="Template name" required><input className="input" value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} /></Field>
          <Field label="Task title" required><input className="input" value={edit.title} onChange={(e) => setEdit({ ...edit, title: e.target.value })} /></Field>
          <Field label="Description" className="md:col-span-2"><textarea rows={3} className="input" value={edit.description || ''} onChange={(e) => setEdit({ ...edit, description: e.target.value })} /></Field>
          <Field label="Project">{sel('projectId', lk?.projects)}</Field>
          <Field label="Department">{sel('departmentId', lk?.departments)}</Field>
          <Field label="Category">{sel('categoryId', lk?.categories)}</Field>
          <Field label="Priority"><select className="input" value={edit.priority} onChange={(e) => setEdit({ ...edit, priority: e.target.value })}>{Object.entries(PRIORITY_META).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}</select></Field>
          <Field label="Estimated hours"><input type="number" step="0.5" className="input" value={edit.estimatedHours ?? ''} onChange={(e) => setEdit({ ...edit, estimatedHours: e.target.value })} /></Field>
          <Field label="Tags (comma separated)"><input className="input" value={edit.tagsText} onChange={(e) => setEdit({ ...edit, tagsText: e.target.value })} /></Field>
        </div>}
      </Modal>
    </Card>
  );
}

/* ---------------- recurring ---------------- */
function Recurring() {
  const qc = useQueryClient(); const { data: lk } = useLookups(); const { data: people } = useDirectory();
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['recurring'], queryFn: () => api.get('/meta/recurring') });
  const [edit, setEdit] = useState<any>(null);
  const save = async () => {
    try {
      const n = (v: any) => (v === '' || v == null ? null : Number(v));
      const body = { title: edit.title, description: edit.description || null, projectId: n(edit.projectId), departmentId: n(edit.departmentId), categoryId: n(edit.categoryId), assigneeId: Number(edit.assigneeId), priority: edit.priority, estimatedHours: n(edit.estimatedHours), durationDays: Number(edit.durationDays) || 1, frequency: edit.frequency, weekday: edit.frequency === 'WEEKLY' ? n(edit.weekday) : null, dayOfMonth: edit.frequency === 'MONTHLY' ? n(edit.dayOfMonth) : null, nextRunDate: edit.nextRunDate, active: edit.active };
      if (edit.id) await api.put(`/meta/recurring/${edit.id}`, body); else await api.post('/meta/recurring', body);
      setEdit(null); qc.invalidateQueries({ queryKey: ['recurring'] }); toast.success('Recurring task saved');
    } catch (e) { err(e); }
  };
  const toggle = async (x: any) => { try { await api.put(`/meta/recurring/${x.id}`, { active: !x.active }); qc.invalidateQueries({ queryKey: ['recurring'] }); } catch (e) { err(e); } };
  const freq = (x: any) => (x.frequency === 'DAILY' ? 'Daily (working days)' : x.frequency === 'WEEKLY' ? `Weekly · ${DAYS[x.weekday ?? 1]}` : `Monthly · day ${x.dayOfMonth ?? 1}`);
  const sel = (k: string, rows: any[] = []) => <select className="input" value={edit[k] || ''} onChange={(e) => setEdit({ ...edit, [k]: e.target.value })}><option value="">—</option>{rows.map((r) => <option key={r.id} value={r.id}>{r.name}</option>)}</select>;
  return (
    <Card title="Recurring tasks" subtitle="A new task is generated automatically at 00:05 on each run date." bodyClass="p-0"
      actions={<button className="btn-primary" onClick={() => setEdit({ title: '', priority: 'MEDIUM', frequency: 'WEEKLY', weekday: 1, dayOfMonth: 1, durationDays: 1, nextRunDate: todayIST(), active: true, assigneeId: '' })}><Plus className="h-4 w-4" />New recurring task</button>}>
      {isLoading ? <Loading /> : !data?.length ? <Empty title="No recurring tasks" /> : (
        <table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Title', 'Assignee', 'Schedule', 'Next run', 'Last run', 'Generated', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
          <tbody className="divide-y divide-slate-100">{data.map((x) => (
            <tr key={x.id} className={cx(!x.active && 'opacity-50')}><td className="td font-medium">{x.title}</td><td className="td">{x.assignee?.name}</td><td className="td">{freq(x)}</td><td className="td">{fmtDate(x.nextRunDate)}</td><td className="td">{fmtDate(x.lastRunDate)}</td><td className="td">{x._count?.tasks ?? 0}</td>
              <td className="td whitespace-nowrap text-right"><button className="btn-ghost" onClick={() => setEdit({ ...x })}>Edit</button><button className="btn-ghost text-xs" onClick={() => toggle(x)}>{x.active ? 'Pause' : 'Resume'}</button></td></tr>
          ))}</tbody></table>
      )}
      <Modal open={!!edit} onClose={() => setEdit(null)} title={edit?.id ? 'Edit recurring task' : 'New recurring task'} size="lg" footer={<><button className="btn-secondary" onClick={() => setEdit(null)}>Cancel</button><button className="btn-primary" disabled={!edit?.title || !edit?.assigneeId} onClick={save}>Save</button></>}>
        {edit && <div className="grid gap-3 md:grid-cols-2">
          <Field label="Title" required className="md:col-span-2"><input className="input" value={edit.title} onChange={(e) => setEdit({ ...edit, title: e.target.value })} /></Field>
          <Field label="Description" className="md:col-span-2"><textarea rows={2} className="input" value={edit.description || ''} onChange={(e) => setEdit({ ...edit, description: e.target.value })} /></Field>
          <Field label="Assignee" required>{sel('assigneeId', people)}</Field>
          <Field label="Project">{sel('projectId', lk?.projects)}</Field>
          <Field label="Department">{sel('departmentId', lk?.departments)}</Field>
          <Field label="Category">{sel('categoryId', lk?.categories)}</Field>
          <Field label="Frequency"><select className="input" value={edit.frequency} onChange={(e) => setEdit({ ...edit, frequency: e.target.value })}><option value="DAILY">Daily</option><option value="WEEKLY">Weekly</option><option value="MONTHLY">Monthly</option></select></Field>
          {edit.frequency === 'WEEKLY' && <Field label="Weekday"><select className="input" value={edit.weekday ?? 1} onChange={(e) => setEdit({ ...edit, weekday: Number(e.target.value) })}>{DAYS.map((d, i) => <option key={d} value={i}>{d}</option>)}</select></Field>}
          {edit.frequency === 'MONTHLY' && <Field label="Day of month (1–28)"><input type="number" min={1} max={28} className="input" value={edit.dayOfMonth ?? 1} onChange={(e) => setEdit({ ...edit, dayOfMonth: e.target.value })} /></Field>}
          <Field label="Next run date"><input type="date" className="input" value={edit.nextRunDate} onChange={(e) => setEdit({ ...edit, nextRunDate: e.target.value })} /></Field>
          <Field label="Duration (working days)"><input type="number" min={1} className="input" value={edit.durationDays} onChange={(e) => setEdit({ ...edit, durationDays: e.target.value })} /></Field>
          <Field label="Priority"><select className="input" value={edit.priority} onChange={(e) => setEdit({ ...edit, priority: e.target.value })}>{Object.entries(PRIORITY_META).map(([k, v]) => <option key={k} value={k}>{v.label}</option>)}</select></Field>
          <Field label="Estimated hours"><input type="number" step="0.5" className="input" value={edit.estimatedHours ?? ''} onChange={(e) => setEdit({ ...edit, estimatedHours: e.target.value })} /></Field>
        </div>}
      </Modal>
    </Card>
  );
}

/* ---------------- excel import ---------------- */
function ExcelImport() {
  const qc = useQueryClient(); const { data: people } = useDirectory(true); const { data: lk } = useLookups();
  const { data: batches } = useQuery<any[]>({ queryKey: ['import-batches'], queryFn: () => api.get('/import/batches') });
  const [file, setFile] = useState<File | null>(null);
  const [p, setP] = useState<any>(null); const [busy, setBusy] = useState(false);
  const [mapping, setMapping] = useState<Record<string, number | null>>({});
  const [sheetKeys, setSheetKeys] = useState<string[]>([]);
  const [skipUnmapped, setSkipUnmapped] = useState(false); const [dept, setDept] = useState('');
  const [sheetView, setSheetView] = useState(''); const [result, setResult] = useState<any>(null);

  const preview = async () => {
    if (!file) return;
    setBusy(true); setResult(null);
    try {
      const fd = new FormData(); fd.append('file', file);
      const r = await api.post('/import/preview', fd);
      setP(r); setSheetKeys(r.sheets.map((s: any) => s.key)); setSheetView(r.sheets[0]?.key || '');
      setMapping(Object.fromEntries(r.names.map((n: any) => [n.raw, n.match === 'suggested' ? null : n.userId])));
      qc.invalidateQueries({ queryKey: ['import-batches'] });
    } catch (e) { err(e); } finally { setBusy(false); }
  };
  const unmapped = p ? p.names.filter((n: any) => !mapping[n.raw]) : [];
  const commit = async () => {
    const newRows = p.sheets.filter((s: any) => sheetKeys.includes(s.key)).reduce((a: number, s: any) => a + s.total - s.duplicates, 0);
    if (!(await confirmDialog({ title: `Import ${newRows} task(s)?`, message: `${unmapped.length ? `${unmapped.length} name(s) are not mapped and will be ${skipUnmapped ? 'skipped' : 'imported without an assignee'}. ` : ''}Duplicates are skipped. Historical daily updates and time entries are NOT created — only what the Excel contains is imported.`, confirmText: 'Import' })).ok) return;
    setBusy(true);
    try {
      const r = await api.post(`/import/${p.batchId}/commit`, { mapping, sheetKeys, skipUnmapped, departmentId: dept ? Number(dept) : null });
      setResult(r); setP(null); setFile(null);
      qc.invalidateQueries(); toast.success(`Imported ${r.created} task(s)`);
    } catch (e) { err(e); } finally { setBusy(false); }
  };
  const sheet = p?.sheets.find((s: any) => s.key === sheetView);
  const matchTone: Record<string, any> = { exact: 'green', alias: 'green', fuzzy: 'amber', suggested: 'amber', none: 'red' };

  return (
    <div className="space-y-4">
      <Card title="Import historical Excel tracker" subtitle="Upload the month-wise Developer Task Report (.xlsx). You'll see a full preview and validation report before anything is saved.">
        <div className="flex flex-wrap items-center gap-3">
          <input type="file" accept=".xlsx" className="text-sm" onChange={(e) => { setFile(e.target.files?.[0] || null); setP(null); setResult(null); }} />
          <button className="btn-primary" disabled={!file || busy} onClick={preview}><Upload className="h-4 w-4" />{busy && !p ? 'Reading…' : 'Preview import'}</button>
        </div>
        <ul className="mt-3 list-disc space-y-0.5 pl-5 text-xs text-slate-500">
          <li>Each sheet becomes a source month; Task IDs are kept and prefixed per month (e.g. OCT26-TASK-101) so the same ID in different months never clashes.</li>
          <li>Rows already imported (same month + Task ID) are flagged as duplicates and skipped.</li>
          <li>Original actual hours, delay days and productivity values are preserved on each task as “Excel” values.</li>
        </ul>
      </Card>

      {result && (
        <Card title={<span className="flex items-center gap-2 text-emerald-700"><CheckCircle2 className="h-5 w-5" />Import complete</span>}>
          <div className="grid grid-cols-2 gap-3 text-sm md:grid-cols-4">
            <div><p className="text-xs text-slate-500">Created</p><p className="text-xl font-semibold">{result.created}</p></div>
            <div><p className="text-xs text-slate-500">Duplicates skipped</p><p className="text-xl font-semibold">{result.skippedDuplicates}</p></div>
            <div><p className="text-xs text-slate-500">Skipped (unmapped)</p><p className="text-xl font-semibold">{result.skippedUnmapped}</p></div>
            <div><p className="text-xs text-slate-500">Imported without assignee</p><p className="text-xl font-semibold">{result.unmappedImported}</p></div>
          </div>
          {!!result.errors?.length && <div className="mt-3 rounded-lg bg-rose-50 p-3 text-xs text-rose-700">{result.errors.slice(0, 20).map((e: any, i: number) => <p key={i}>{typeof e === 'string' ? e : JSON.stringify(e)}</p>)}</div>}
        </Card>
      )}

      {p && (
        <>
          <div className="grid gap-4 xl:grid-cols-3">
            <Card title="Sheets" subtitle={p.fileName}>
              <ul className="space-y-2">{p.sheets.map((s: any) => (
                <li key={s.key} className="flex items-center justify-between gap-2 text-sm">
                  <label className="flex items-center gap-2"><input type="checkbox" checked={sheetKeys.includes(s.key)} onChange={(e) => setSheetKeys(e.target.checked ? [...sheetKeys, s.key] : sheetKeys.filter((k) => k !== s.key))} /><span className="font-medium">{s.label}</span></label>
                  <span className="text-xs text-slate-500">{s.total} rows{s.duplicates ? <span className="text-amber-600"> · {s.duplicates} duplicate</span> : ''}</span>
                </li>
              ))}</ul>
              <div className="mt-4 space-y-3 border-t border-slate-100 pt-3">
                <Field label="Default department for imported tasks"><select className="input" value={dept} onChange={(e) => setDept(e.target.value)}><option value="">None</option>{lk?.departments.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
                <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={skipUnmapped} onChange={(e) => setSkipUnmapped(e.target.checked)} />Skip rows whose developer is not mapped</label>
                <button className="btn-primary w-full justify-center" disabled={busy || !sheetKeys.length} onClick={commit}>{busy ? 'Importing…' : 'Commit import'}</button>
              </div>
            </Card>
            <Card title="Employee mapping" subtitle="Match each name in the Excel to a portal user. Unmatched names are flagged." className="xl:col-span-2" bodyClass="p-0">
              {unmapped.length > 0 && <div className="flex items-center gap-2 border-b border-amber-100 bg-amber-50 px-4 py-2 text-xs text-amber-800"><AlertTriangle className="h-4 w-4" />{unmapped.length} name(s) need a mapping: {unmapped.map((n: any) => n.raw).join(', ')}</div>}
              <table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['Name in Excel', 'Rows', 'Match', 'Portal user'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
                <tbody className="divide-y divide-slate-100">{p.names.map((n: any) => (
                  <tr key={n.raw}><td className="td font-medium">{n.raw}</td><td className="td">{n.count}</td><td className="td"><Badge tone={mapping[n.raw] ? matchTone[n.match] || 'slate' : 'red'}>{mapping[n.raw] ? n.match : n.match === 'suggested' ? 'suggested – confirm' : 'not mapped'}</Badge></td>
                    <td className="td"><select className="input" value={mapping[n.raw] ?? ''} onChange={(e) => setMapping({ ...mapping, [n.raw]: e.target.value ? Number(e.target.value) : null })}>
                      <option value="">— Not mapped —</option>{people?.map((u) => <option key={u.id} value={u.id}>{u.name}{n.match === 'suggested' && n.userId === u.id ? ' (suggested)' : ''}</option>)}
                    </select></td></tr>
                ))}</tbody></table>
            </Card>
          </div>
          <Card title="Row preview & validation" bodyClass="p-0" actions={<select className="input w-56" value={sheetView} onChange={(e) => setSheetView(e.target.value)}>{p.sheets.map((s: any) => <option key={s.key} value={s.key}>{s.label}</option>)}</select>}>
            {!sheet ? <Empty /> : (
              <div className="max-h-[560px] overflow-auto"><table className="min-w-full text-sm"><thead className="sticky top-0 bg-slate-50"><tr>{['Row', 'New ID', 'Developer', 'Task', 'Status', 'Start', 'Planned end', 'Revised', 'Closed', 'Est h', 'Act h', 'Delay', 'Validation'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
                <tbody className="divide-y divide-slate-100">{sheet.rows.map((r: any) => (
                  <tr key={r.rowNum} className={cx(r.duplicate && 'bg-slate-50 text-slate-400', r.issues?.length && 'bg-rose-50/50')}>
                    <td className="td text-xs">{r.rowNum}</td><td className="td whitespace-nowrap font-mono text-xs">{r.code || 'auto'}</td><td className="td whitespace-nowrap">{r.developerRaw}</td><td className="td min-w-[240px]">{r.title}</td>
                    <td className="td whitespace-nowrap text-xs">{r.statusRaw || '—'} → <b>{r.status}</b></td><td className="td whitespace-nowrap">{fmtDate(r.startDate)}</td><td className="td whitespace-nowrap">{fmtDate(r.plannedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(r.revisedEndDate)}</td><td className="td whitespace-nowrap">{fmtDate(r.actualCompletionDate)}</td>
                    <td className="td">{r.estimatedHours ?? ''}</td><td className="td">{r.actualHours ?? ''}</td><td className="td">{r.delayDays ?? ''}</td>
                    <td className="td min-w-[220px] text-xs">{r.duplicate && <Badge tone="slate">duplicate – skipped</Badge>}{r.issues?.map((x: string) => <p key={x} className="text-rose-600">✖ {x}</p>)}{r.warnings?.map((x: string) => <p key={x} className="text-amber-700">⚠ {x}</p>)}</td>
                  </tr>
                ))}</tbody></table></div>
            )}
          </Card>
        </>
      )}

      <Card title="Import history" bodyClass="p-0">
        {!batches?.length ? <Empty title="No imports yet" /> : (
          <table className="min-w-full text-sm"><thead className="bg-slate-50/80"><tr>{['#', 'File', 'Status', 'Previewed', 'Committed', 'Result'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
            <tbody className="divide-y divide-slate-100">{batches.map((b) => (
              <tr key={b.id}><td className="td">{b.id}</td><td className="td">{b.fileName}</td><td className="td"><Badge tone={b.status === 'COMMITTED' ? 'green' : 'slate'}>{b.status}</Badge></td><td className="td text-xs">{fmtDateTime(b.createdAt)}</td><td className="td text-xs">{fmtDateTime(b.committedAt)}</td>
                <td className="td text-xs text-slate-600">{b.summary ? `${b.summary.created} created · ${b.summary.skippedDuplicates} duplicates skipped` : '—'}</td></tr>
            ))}</tbody></table>
        )}
      </Card>
    </div>
  );
}

/* ---------------- scheduled daily report e-mail ---------------- */
function EmailReport() {
  const qc = useQueryClient();
  const { data, isLoading } = useQuery<any>({ queryKey: ['settings'], queryFn: () => api.get('/meta/settings') });
  const { data: st, refetch } = useQuery<any>({ queryKey: ['email-report'], queryFn: () => api.get('/meta/email-report') });
  const [f, setF] = useState<any>(null); const [busy, setBusy] = useState(''); const [testTo, setTestTo] = useState(''); const [zCode, setZCode] = useState('');
  useEffect(() => { if (data) setF({ emailReportEnabled: data.emailReportEnabled, emailReportTime: data.emailReportTime, emailReportToIds: data.emailReportToIds || [], emailReportCcIds: data.emailReportCcIds || [] }); }, [data]);
  if (isLoading || !f) return <Loading />;
  const set = (k: string, v: any) => setF({ ...f, [k]: v });
  const save = async () => {
    if (f.emailReportEnabled && f.emailReportToIds.length + f.emailReportCcIds.length === 0) { toast.error('Choose at least one recipient'); return; }
    setBusy('save');
    try { const s = await api.put('/meta/settings', f); qc.setQueryData(['settings'], s); await refetch(); toast.success('Email report settings saved'); } catch (e) { err(e); } finally { setBusy(''); }
  };
  const test = async () => {
    setBusy('test');
    try { await api.post('/meta/email-report/test', { to: testTo }); toast.success(`Test e-mail sent to ${testTo}`); } catch (e) { err(e); } finally { setBusy(''); }
  };
  const sendNow = async () => {
    if (!(await confirmDialog({ title: "Send today's report now?", message: 'The Daily Task Report goes to all recipients now and counts as today\'s report (the scheduled e-mail will not be sent again today).', confirmText: 'Send now' })).ok) return;
    setBusy('now');
    try { const r: any = await api.post('/meta/email-report/send-now'); toast.success(`Report sent to ${r.recipients} recipient(s)`); await refetch(); } catch (e) { err(e); await refetch(); } finally { setBusy(''); }
  };
  const connectZoho = async () => {
    setBusy('zoho');
    try { const r: any = await api.post('/meta/email-report/zoho/connect', { code: zCode.trim() }); setZCode(''); toast.success(`Zoho mailbox connected: ${r.mailbox}`); await refetch(); } catch (e) { err(e); } finally { setBusy(''); }
  };
  const disconnectZoho = async () => {
    if (!(await confirmDialog({ title: 'Disconnect the Zoho mailbox?', message: 'The portal stops sending e-mails until a mailbox is connected again. Nothing changes in the mailbox itself.', confirmText: 'Disconnect' })).ok) return;
    setBusy('zoho');
    try { await api.post('/meta/email-report/zoho/disconnect'); toast.success('Zoho mailbox disconnected'); await refetch(); } catch (e) { err(e); } finally { setBusy(''); }
  };
  const z = st?.zoho;
  const last = st?.last;
  return (
    <div className="space-y-4">
      {st && !st.configured && (
        <div className="flex items-start gap-2 rounded-xl border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800"><AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <span><b>E-mail sending is not set up yet.</b> {st.problem}{z?.clientReady ? '' : ' Add the e-mail settings in the hosting environment (see RENDER-AZURE-GUIDE.md), then refresh this page.'}</span></div>
      )}
      <Card title="Daily Task Report by e-mail" subtitle="Every working day at the chosen time, the complete Daily Task Report (summary in the e-mail, full report attached as PDF) is e-mailed to the recipients below. Weekends and holidays are skipped."
        actions={<button className="btn-primary" disabled={!!busy} onClick={save}><Save className="h-4 w-4" />Save</button>}>
        <div className="grid gap-4 md:grid-cols-2">
          <label className="flex items-start gap-2 text-sm md:col-span-2"><input type="checkbox" className="mt-0.5 h-4 w-4 rounded border-slate-300 text-brand-600" checked={!!f.emailReportEnabled} onChange={(e) => set('emailReportEnabled', e.target.checked)} />
            <span><span className="font-medium text-slate-800">Send the daily report automatically</span><span className="block text-xs text-slate-500">Turn off to pause the e-mails without losing the settings.</span></span></label>
          <Field label="Send time (India time)" hint="The report covers the same day, so choose a time after the team submits daily updates."><input type="time" className="input" value={f.emailReportTime} onChange={(e) => set('emailReportTime', e.target.value)} /></Field>
          <div />
          <Field label="To" hint="Main recipient(s), e.g. Ganesh Sir"><UserPicker multiple value={f.emailReportToIds} onChange={(v) => set('emailReportToIds', v)} placeholder="Choose recipients" /></Field>
          <Field label="CC" hint="Copied recipients, e.g. the whole team"><UserPicker multiple value={f.emailReportCcIds} exclude={f.emailReportToIds} onChange={(v) => set('emailReportCcIds', v)} placeholder="Optional" /></Field>
        </div>
        {st?.missingEmail?.length > 0 && (
          <p className="mt-3 rounded-lg bg-red-50 p-2 text-xs text-red-700">No valid e-mail address for: <b>{st.missingEmail.join(', ')}</b>. They will not receive the report – add their e-mail in User Management.</p>
        )}
      </Card>
      {z && (
        <Card title="Zoho mailbox" subtitle="The reports are sent by Zoho Mail from this mailbox, so they arrive like any company e-mail and are kept in its Sent folder.">
          {z.connected ? (
            <div className="flex flex-wrap items-center justify-between gap-3 text-sm">
              <div><Badge tone="green">Connected</Badge> <b>{z.mailbox || 'mailbox (connected on the server)'}</b>
                {z.connectedAt && <span className="block text-xs text-slate-500">Connected {fmtDateTime(z.connectedAt)}{z.connectedBy ? ` by ${z.connectedBy}` : ''}</span>}</div>
              <button className="btn-secondary" disabled={!!busy} onClick={disconnectZoho}>Disconnect</button>
            </div>
          ) : !z.clientReady ? (
            <p className="text-sm text-slate-600">Add <b>Zoho__ClientId</b> and <b>Zoho__ClientSecret</b> in the hosting environment first (see RENDER-AZURE-GUIDE.md), then refresh this page.</p>
          ) : (
            <div className="space-y-3 text-sm">
              <ol className="list-decimal space-y-1 pl-5 text-slate-600">
                <li>Sign in to <a className="text-brand-600 underline" href={z.console} target="_blank" rel="noreferrer">{z.console?.replace('https://', '')}</a> with the mailbox that should send the reports, and open your <b>Self Client</b>.</li>
                <li>On the <b>Generate Code</b> tab, enter the scope <code className="select-all rounded bg-slate-100 px-1">{z.scopes}</code>, time duration <b>10 minutes</b>, any description, then <b>Create</b>.</li>
                <li>Copy the code and paste it here straight away (it works once, for a few minutes).</li>
              </ol>
              <div className="flex gap-2"><input className="input" placeholder="1000.xxxxxxxx.xxxxxxxx" value={zCode} onChange={(e) => setZCode(e.target.value)} autoComplete="off" />
                <button className="btn-primary whitespace-nowrap" disabled={!!busy || zCode.trim().length < 10} onClick={connectZoho}>{busy === 'zoho' ? 'Connecting…' : 'Connect'}</button></div>
            </div>
          )}
        </Card>
      )}
      <Card title="Status & test">
        <div className="grid gap-4 md:grid-cols-2">
          <div className="space-y-1 text-sm">
            <div><span className="text-slate-500">Sending through:</span> <b>{st?.provider || '—'}</b>{st?.fromAddress ? <> from <b>{st.fromAddress}</b></> : null}</div>
            <div><span className="text-slate-500">Saved recipients:</span> {st ? `${st.to.length} in To, ${st.cc.length} in CC` : '—'}</div>
            <div><span className="text-slate-500">Last e-mail:</span>{' '}
              {last ? <>{last.ok ? <Badge tone="green">Sent</Badge> : <Badge tone="red">Failed</Badge>} {fmtDateTime(last.at)} · {last.kind === 'MANUAL' ? 'sent manually' : 'scheduled'}{last.message ? <span className="block text-xs text-slate-500">{last.message}</span> : null}</> : 'none yet'}</div>
          </div>
          <div className="space-y-3">
            <Field label="Send a test to one address" hint="Today's report, marked [TEST]. Only this address receives it.">
              <div className="flex gap-2"><input className="input" type="email" placeholder="name@horizonprodata.com" value={testTo} onChange={(e) => setTestTo(e.target.value)} />
                <button className="btn-secondary whitespace-nowrap" disabled={!!busy || !testTo || !st?.configured} onClick={test}><Mail className="h-4 w-4" />{busy === 'test' ? 'Sending…' : 'Send test'}</button></div>
            </Field>
            <button className="btn-secondary" disabled={!!busy || !st?.configured} onClick={sendNow}><Send className="h-4 w-4" />{busy === 'now' ? 'Sending…' : "Send today's report now"}</button>
          </div>
        </div>
      </Card>
    </div>
  );
}
