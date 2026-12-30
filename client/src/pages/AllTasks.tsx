import { useEffect, useMemo, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { ListChecks, Download, Columns3, Filter, X, Plus, ArrowUpDown, ArrowUp, ArrowDown, Search, Archive, Trash2, CheckCircle2, FlaskConical, ServerCog } from 'lucide-react';
import { api, download } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Empty, StatusBadge, PriorityBadge, Progress, Pagination, useLookups, useDirectory, Dropdown, MenuItem, confirmDialog, cx, Tabs } from '../components/ui';
import { ForwardTestingModal } from '../components/TaskActions';
import { fmtDate, fmtHours } from '../lib/format';
import type { Paged, Task } from '../lib/types';

const COLS = [
  { key: 'code', label: 'Task ID', sort: 'code' }, { key: 'assignee', label: 'Employee', sort: 'assignee' }, { key: 'title', label: 'Task Name', sort: 'title' },
  { key: 'project', label: 'Project', sort: 'project' }, { key: 'priority', label: 'Priority', sort: 'priority' }, { key: 'startDate', label: 'Start Date', sort: 'startDate' },
  { key: 'plannedEndDate', label: 'Planned End', sort: 'plannedEndDate' }, { key: 'revisedEndDate', label: 'Revised Date', sort: 'revisedEndDate' },
  { key: 'status', label: 'Status', sort: 'status' }, { key: 'estimatedHours', label: 'Est. Hrs', sort: 'estimatedHours' }, { key: 'actualHours', label: 'Actual Hrs', sort: 'actualHours' },
  { key: 'delayDays', label: 'Delay Days', sort: 'delayDays' }, { key: 'progress', label: 'Completion %', sort: 'progress' }, { key: 'latestRemark', label: 'Latest Remarks' },
  { key: 'actualCompletionDate', label: 'Closed On', sort: 'actualCompletionDate', hidden: true }, { key: 'department', label: 'Department', hidden: true }, { key: 'legacyTaskId', label: 'Legacy ID', hidden: true }, { key: 'tester', label: 'Tester', sort: 'tester', hidden: true },
] as const;
type ColKey = (typeof COLS)[number]['key'];
const LS = 'ph.tasks.cols';

const VIEWS = [
  { value: '', label: 'All' }, { value: 'active', label: 'Open' }, { value: 'inprogress', label: 'In Progress' }, { value: 'pending', label: 'Pending' },
  { value: 'overdue', label: 'Overdue' }, { value: 'review', label: 'Awaiting Review' }, { value: 'testing', label: 'Testing Pending' }, { value: 'hosting', label: 'Hosting Pending' }, { value: 'onhold', label: 'On Hold' }, { value: 'completed', label: 'Completed' }, { value: 'closed', label: 'Closed' },
];

export default function AllTasks() {
  const { isManager, can } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [sp, setSp] = useSearchParams();
  const params = Object.fromEntries(sp.entries());
  const { data: lk } = useLookups();
  const { data: people } = useDirectory(true);
  const [showFilters, setShowFilters] = useState(false);
  const [q, setQ] = useState(params.q || '');
  const [sel, setSel] = useState<number[]>([]);
  const [fwd, setFwd] = useState<Task | null>(null);
  const [visible, setVisible] = useState<ColKey[]>(() => {
    try { const v = JSON.parse(localStorage.getItem(LS) || 'null'); if (Array.isArray(v)) return v; } catch { /* */ }
    return COLS.filter((c) => !(c as any).hidden).map((c) => c.key);
  });
  useEffect(() => localStorage.setItem(LS, JSON.stringify(visible)), [visible]);
  useEffect(() => { const t = setTimeout(() => { if ((params.q || '') !== q) update({ q, page: '' }); }, 350); return () => clearTimeout(t); }, [q]);

  const page = Number(params.page || 1); const pageSize = Number(params.pageSize || 25);
  const { data, isLoading, isFetching } = useQuery<Paged<Task>>({ queryKey: ['tasks', params], queryFn: () => api.get('/tasks', { ...params, page, pageSize }), placeholderData: (p) => p });
  const update = (patch: Record<string, string | undefined>) => {
    const n = new URLSearchParams(sp);
    Object.entries(patch).forEach(([k, v]) => (v ? n.set(k, v) : n.delete(k)));
    if (!('page' in patch)) n.delete('page');
    setSp(n, { replace: true });
  };
  const sortBy = (key?: string) => { if (!key) return; const dir = params.sort === key && params.dir === 'asc' ? 'desc' : 'asc'; update({ sort: key, dir }); };
  const activeFilters = ['assigneeId', 'departmentId', 'projectId', 'status', 'priority', 'startFrom', 'startTo', 'plannedFrom', 'plannedTo', 'completedFrom', 'completedTo', 'createdFrom', 'createdTo', 'mine', 'archived', 'source', 'tag'].filter((k) => params[k]);

  const bulk = useMutation({
    mutationFn: (b: any) => api.post('/tasks/bulk/update', { ids: sel, ...b }),
    onSuccess: (r: any) => { toast.success(`${r.updated} task(s) updated${r.errors.length ? `, ${r.errors.length} failed` : ''}`); if (r.errors.length) toast.error(r.errors[0].error); setSel([]); qc.invalidateQueries({ queryKey: ['tasks'] }); },
    onError: (e: any) => toast.error(e.message),
  });
  const doBulk = async (action: string, value?: any) => {
    const needsReason = action === 'delete' || action === 'status' || action === 'assignee';
    const r = await confirmDialog({ title: `Bulk update ${sel.length} task(s)`, message: action === 'delete' ? 'Deleted tasks are hidden but kept in the audit history (soft delete).' : 'This change is recorded in each task\'s history.', danger: action === 'delete', reason: action === 'delete' ? 'required' : needsReason, confirmText: 'Apply' });
    if (r.ok) bulk.mutate({ action, value, reason: r.reason });
  };
  const approve = useMutation({
    mutationFn: ({ id, comment }: { id: number; comment?: string }) => api.post(`/tasks/${id}/approve`, { comment }),
    onSuccess: () => { toast.success('Task approved & completed'); ['tasks', 'dashboard'].forEach((k) => qc.invalidateQueries({ queryKey: [k] })); },
    onError: (e: any) => toast.error(e.message),
  });
  const doApprove = async (t: Task) => {
    const r = await confirmDialog({ title: t.testResult ? `Approve ${t.code}?` : `Approve ${t.code} directly, without testing?`, message: 'The task will be marked as completed.', reason: true, reasonLabel: 'Comment (optional)', confirmText: 'Approve' });
    if (r.ok) approve.mutate({ id: t.id, comment: r.reason });
  };
  const hosted = useMutation({
    mutationFn: ({ id, comment }: { id: number; comment?: string }) => api.post(`/tasks/${id}/hosting-done`, { comment }),
    onSuccess: () => { toast.success('Hosting completed'); ['tasks', 'dashboard'].forEach((k) => qc.invalidateQueries({ queryKey: [k] })); },
    onError: (e: any) => toast.error(e.message),
  });
  const doHosted = async (t: Task) => {
    const r = await confirmDialog({ title: `${t.code}: hosting completed?`, message: t.hostingFromCategory === 'TESTING' ? `The task goes back to Testing Pending${t.tester ? ` with ${t.tester.name}` : ''}.` : 'The task goes back to the status it had before.', reason: true, reasonLabel: 'Note (optional)', confirmText: 'Confirm' });
    if (r.ok) hosted.mutate({ id: t.id, comment: r.reason });
  };
  // shown under the task name: the last table column is often scrolled out of view
  const reviewActions = (t: Task) => can('TASK_REVIEW') && ['REVIEW', 'TESTING', 'HOSTING'].includes(t.statusCategory) && (
    <div className="mt-1.5 flex flex-wrap gap-1.5">
      {t.statusCategory === 'REVIEW' ? <>
        <button className="btn-primary btn-sm" onClick={() => setFwd(t)}><FlaskConical className="h-3.5 w-3.5" />{t.testResult ? 'Test again' : 'Forward to testing'}</button>
        <button className="btn-success btn-sm" onClick={() => doApprove(t)}><CheckCircle2 className="h-3.5 w-3.5" />{t.testResult ? 'Approve' : 'Approve directly'}</button>
      </> : t.statusCategory === 'HOSTING' ? <button className="btn-success btn-sm" onClick={() => doHosted(t)}><ServerCog className="h-3.5 w-3.5" />Hosting completed</button>
        : <button className="btn-secondary btn-sm" onClick={() => setFwd(t)}>Change tester</button>}
    </div>
  );
  const exportAs = (format: string) => download('/reports/tasks/export', { ...params, format, page: undefined, pageSize: undefined } as any).catch((e) => toast.error(e.message));

  const items = data?.items || [];
  const allSel = items.length > 0 && items.every((t) => sel.includes(t.id));
  const show = (k: ColKey) => visible.includes(k) || (k === 'tester' && ['testing', 'hosting'].includes(params.view));
  const statuses = lk?.statuses || [];
  const chipLabel = (k: string) => {
    const v = params[k];
    if (k === 'assigneeId') return `${params.view === 'testing' ? 'Tester' : 'Employee'}: ${v.split(',').map((x) => people?.find((p) => String(p.id) === x)?.name || x).join(', ')}`;
    if (k === 'departmentId') return `Dept: ${lk?.departments.find((d) => String(d.id) === v)?.name || v}`;
    if (k === 'projectId') return `Project: ${lk?.projects.find((d) => String(d.id) === v)?.name || v}`;
    if (k === 'status') return `Status: ${v.split(',').map((x) => statuses.find((s) => s.key === x)?.label || x).join(', ')}`;
    if (k === 'mine') return 'Only my tasks';
    return `${k}: ${v}`;
  };

  return (
    <div>
      <PageHeader icon={<ListChecks className="h-5 w-5" />} title="All Tasks" subtitle={`${data?.total ?? '…'} tasks${isFetching ? ' · refreshing…' : ''}`}
        actions={<>
          <Dropdown label={<button className="btn-secondary"><Download className="h-4 w-4" />Export</button>}>
            <MenuItem onClick={() => exportAs('xlsx')}>Excel (.xlsx)</MenuItem><MenuItem onClick={() => exportAs('pdf')}>PDF</MenuItem><MenuItem onClick={() => exportAs('csv')}>CSV</MenuItem>
          </Dropdown>
          {can('TASK_CREATE') && <Link to="/tasks/new" className="btn-primary"><Plus className="h-4 w-4" />New task</Link>}
        </>} />

      <Tabs value={params.view || ''} onChange={(v) => update({ view: v || undefined })} tabs={VIEWS} className="mb-3" />

      <Card bodyClass="p-0">
        <div className="flex flex-wrap items-center gap-2 border-b border-slate-100 p-3">
          <div className="relative min-w-[220px] flex-1"><Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" /><input className="input pl-9" placeholder="Search ID, title, remarks, employee, project…" value={q} onChange={(e) => setQ(e.target.value)} /></div>
          <button className={cx('btn-secondary', showFilters && 'border-brand-300 text-brand-700')} onClick={() => setShowFilters((s) => !s)}><Filter className="h-4 w-4" />Filters{activeFilters.length ? ` (${activeFilters.length})` : ''}</button>
          <Dropdown label={<button className="btn-secondary"><Columns3 className="h-4 w-4" />Columns</button>}>
            <div className="max-h-80 overflow-y-auto" onClick={(e) => e.stopPropagation()}>
              {COLS.map((c) => (
                <label key={c.key} className="flex cursor-pointer items-center gap-2 px-3 py-1.5 text-sm hover:bg-slate-50">
                  <input type="checkbox" className="accent-brand-600" checked={show(c.key)} onChange={() => setVisible((v) => (v.includes(c.key) ? v.filter((x) => x !== c.key) : [...v, c.key]))} />{c.label}
                </label>
              ))}
            </div>
          </Dropdown>
        </div>
        {showFilters && (
          <div className="grid gap-3 border-b border-slate-100 bg-slate-50/60 p-3 sm:grid-cols-2 lg:grid-cols-4 xl:grid-cols-6">
            <select className="input" value={params.assigneeId || ''} onChange={(e) => update({ assigneeId: e.target.value })}><option value="">All employees</option>{people?.map((p) => <option key={p.id} value={p.id}>{p.name}{p.status !== 'ACTIVE' ? ' (inactive)' : ''}</option>)}</select>
            <select className="input" value={params.departmentId || ''} onChange={(e) => update({ departmentId: e.target.value })}><option value="">All departments</option>{lk?.departments.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
            <select className="input" value={params.projectId || ''} onChange={(e) => update({ projectId: e.target.value })}><option value="">All projects</option>{lk?.projects.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
            <select className="input" value={params.status || ''} onChange={(e) => update({ status: e.target.value })}><option value="">Any status</option>{statuses.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}</select>
            <select className="input" value={params.priority || ''} onChange={(e) => update({ priority: e.target.value })}><option value="">Any priority</option>{['CRITICAL', 'HIGH', 'MEDIUM', 'LOW'].map((p) => <option key={p} value={p}>{p}</option>)}</select>
            <select className="input" value={params.source || ''} onChange={(e) => update({ source: e.target.value })}><option value="">All sources</option><option value="native">Created in portal</option><option value="imported">Imported from Excel</option><option value="2026-10">Excel – Oct 2026</option><option value="2026-11">Excel – Nov 2026</option><option value="2026-12">Excel – Dec 2026</option></select>
            <label className="text-xs text-slate-500">Start from<input type="date" className="input mt-0.5" value={params.startFrom || ''} onChange={(e) => update({ startFrom: e.target.value })} /></label>
            <label className="text-xs text-slate-500">Start to<input type="date" className="input mt-0.5" value={params.startTo || ''} onChange={(e) => update({ startTo: e.target.value })} /></label>
            <label className="text-xs text-slate-500">Planned end from<input type="date" className="input mt-0.5" value={params.plannedFrom || ''} onChange={(e) => update({ plannedFrom: e.target.value })} /></label>
            <label className="text-xs text-slate-500">Planned end to<input type="date" className="input mt-0.5" value={params.plannedTo || ''} onChange={(e) => update({ plannedTo: e.target.value })} /></label>
            <label className="flex items-center gap-2 text-sm text-slate-600"><input type="checkbox" className="accent-brand-600" checked={params.archived === '1'} onChange={(e) => update({ archived: e.target.checked ? '1' : undefined })} />Archived only</label>
            <button className="btn-ghost justify-start text-rose-600" onClick={() => { setQ(''); setSp(new URLSearchParams(params.view ? { view: params.view } : {})); }}><X className="h-4 w-4" />Clear filters</button>
          </div>
        )}
        {activeFilters.length > 0 && (
          <div className="flex flex-wrap gap-1.5 border-b border-slate-100 px-3 py-2">
            {activeFilters.map((k) => <span key={k} className="chip bg-brand-50 text-brand-700">{chipLabel(k)}<button onClick={() => update({ [k]: undefined })}><X className="h-3 w-3" /></button></span>)}
          </div>
        )}
        {sel.length > 0 && isManager && (
          <div className="flex flex-wrap items-center gap-2 border-b border-brand-100 bg-brand-50 px-3 py-2 text-sm">
            <b className="text-brand-800">{sel.length} selected</b>
            <select className="input w-auto py-1 text-xs" defaultValue="" onChange={(e) => { if (e.target.value) doBulk('status', e.target.value); e.target.value = ''; }}><option value="">Set status…</option>{statuses.filter((s) => s.active && s.category !== 'TESTING').map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}</select>
            <select className="input w-auto py-1 text-xs" defaultValue="" onChange={(e) => { if (e.target.value) doBulk('priority', e.target.value); e.target.value = ''; }}><option value="">Set priority…</option>{['CRITICAL', 'HIGH', 'MEDIUM', 'LOW'].map((p) => <option key={p} value={p}>{p}</option>)}</select>
            <select className="input w-auto py-1 text-xs" defaultValue="" onChange={(e) => { if (e.target.value) doBulk('assignee', e.target.value); e.target.value = ''; }}><option value="">Reassign to…</option>{people?.filter((p) => p.status === 'ACTIVE').map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
            <input type="date" className="input w-auto py-1 text-xs" title="Set revised end date" onChange={(e) => { if (e.target.value) doBulk('revisedEndDate', e.target.value); }} />
            <button className="btn-secondary btn-sm" onClick={() => doBulk(params.archived === '1' ? 'unarchive' : 'archive')}><Archive className="h-3.5 w-3.5" />{params.archived === '1' ? 'Unarchive' : 'Archive'}</button>
            {can('TASK_DELETE') && <button className="btn-danger btn-sm" onClick={() => doBulk('delete')}><Trash2 className="h-3.5 w-3.5" />Delete</button>}
            <button className="btn-ghost btn-sm ml-auto" onClick={() => setSel([])}>Clear</button>
          </div>
        )}
        {isLoading ? <Loading /> : !items.length ? <Empty title="No tasks match these filters" hint="Try clearing filters or searching a different term." /> : (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-100">
              <thead className="bg-slate-50/80">
                <tr>
                  {isManager && <th className="th w-8"><input type="checkbox" className="accent-brand-600" checked={allSel} onChange={() => setSel(allSel ? [] : items.map((t) => t.id))} /></th>}
                  {COLS.filter((c) => show(c.key)).map((c) => (
                    <th key={c.key} className="th">
                      {'sort' in c && c.sort ? (
                        <button className="inline-flex items-center gap-1 hover:text-slate-800" onClick={() => sortBy(c.sort)}>{c.label}
                          {params.sort === c.sort ? (params.dir === 'asc' ? <ArrowUp className="h-3 w-3" /> : <ArrowDown className="h-3 w-3" />) : <ArrowUpDown className="h-3 w-3 opacity-30" />}
                        </button>
                      ) : c.label}
                    </th>
                  ))}
                  <th className="th text-right">Action</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100 bg-white">
                {items.map((t) => (
                  <tr key={t.id} className={cx('hover:bg-slate-50/70', sel.includes(t.id) && 'bg-brand-50/40')}>
                    {isManager && <td className="td"><input type="checkbox" className="accent-brand-600" checked={sel.includes(t.id)} onChange={() => setSel((s) => (s.includes(t.id) ? s.filter((x) => x !== t.id) : [...s, t.id]))} /></td>}
                    {show('code') && <td className="td whitespace-nowrap"><Link to={`/tasks/${t.id}`} className="font-mono text-xs font-semibold text-brand-600 hover:underline">{t.code}</Link>{t.sourceSheet && <span className="ml-1 chip bg-slate-100 px-1 text-[9px] text-slate-500">XLS</span>}</td>}
                    {show('assignee') && <td className="td whitespace-nowrap text-slate-700">{t.assignee?.name || <span className="text-slate-400">{t.legacyAssigneeName || '—'}</span>}{!!t.members?.length && <span className="ml-1 text-xs text-slate-400">+{t.members.length}</span>}</td>}
                    {show('title') && <td className="td min-w-[240px] max-w-[380px]"><Link to={`/tasks/${t.id}`} className="line-clamp-2 font-medium text-slate-800 hover:text-brand-700">{t.title}</Link>{reviewActions(t)}</td>}
                    {show('project') && <td className="td whitespace-nowrap text-slate-600">{t.project?.name || '—'}</td>}
                    {show('priority') && <td className="td"><PriorityBadge p={t.priority} /></td>}
                    {show('startDate') && <td className="td whitespace-nowrap text-slate-600">{fmtDate(t.startDate)}</td>}
                    {show('plannedEndDate') && <td className="td whitespace-nowrap text-slate-600">{fmtDate(t.plannedEndDate)}</td>}
                    {show('revisedEndDate') && <td className="td whitespace-nowrap text-slate-600">{fmtDate(t.revisedEndDate)}</td>}
                    {show('status') && <td className="td"><StatusBadge label={t.statusLabel} color={t.statusColor} />{(t.statusCategory === 'TESTING' || t.hostingFromCategory === 'TESTING') && t.tester && <p className="mt-0.5 whitespace-nowrap text-[11px] text-violet-700">with {t.tester.name}</p>}{t.statusCategory === 'REVIEW' && t.testResult && <p className={cx('mt-0.5 whitespace-nowrap text-[11px]', t.testResult === 'PASSED' ? 'text-emerald-700' : 'text-rose-600')}>Testing {t.testResult.toLowerCase()}</p>}{t.isOverdue && <span className="ml-1 chip bg-rose-600 text-white">Overdue</span>}</td>}
                    {show('estimatedHours') && <td className="td text-right tabular-nums">{fmtHours(t.estimatedHours)}</td>}
                    {show('actualHours') && <td className="td text-right tabular-nums">{fmtHours(t.actualHours)}</td>}
                    {show('delayDays') && <td className={cx('td text-right tabular-nums', t.delayDays > 0 ? 'font-semibold text-rose-600' : 'text-slate-400')}>{t.delayDays || 0}</td>}
                    {show('progress') && <td className="td min-w-[120px]"><Progress value={t.progress} /></td>}
                    {show('latestRemark') && <td className="td max-w-[280px] text-xs text-slate-500"><span className="line-clamp-2">{t.latestRemark || '—'}</span></td>}
                    {show('actualCompletionDate') && <td className="td whitespace-nowrap text-slate-600">{fmtDate(t.actualCompletionDate)}</td>}
                    {show('department') && <td className="td whitespace-nowrap text-slate-600">{t.department?.name || '—'}</td>}
                    {show('legacyTaskId') && <td className="td whitespace-nowrap font-mono text-xs text-slate-500">{t.legacyTaskId || '—'}</td>}
                    {show('tester') && <td className="td whitespace-nowrap text-slate-700">{t.tester?.name || '—'}</td>}
                    <td className="td whitespace-nowrap text-right">
                      {!show('title') && reviewActions(t)}
                      <button className="btn-ghost btn-sm" onClick={() => nav(`/tasks/${t.id}`)}>Open</button>
                      {can('TASK_EDIT_ANY') && <button className="btn-ghost btn-sm" onClick={() => nav(`/tasks/${t.id}/edit`)}>Edit</button>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <Pagination page={page} pageSize={pageSize} total={data?.total || 0} onPage={(p) => update({ page: String(p) })} onPageSize={(n) => update({ pageSize: String(n), page: undefined })} />
      </Card>
      <ForwardTestingModal task={fwd} onClose={() => setFwd(null)} />
    </div>
  );
}
