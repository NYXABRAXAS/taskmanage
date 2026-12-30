import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { KanbanSquare, AlertTriangle, Calendar } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { PageHeader, Loading, Avatar, PriorityBadge, useLookups, useDirectory, confirmDialog, cx } from '../components/ui';
import { ForwardTestingModal } from '../components/TaskActions';
import { fmtDate } from '../lib/format';
import type { Paged, Task } from '../lib/types';

export default function Kanban() {
  const { isManager, can } = useAuth();
  const qc = useQueryClient();
  const { data: lk } = useLookups();
  const { data: people } = useDirectory();
  const [who, setWho] = useState(isManager || can('REPORTS_ALL') ? '' : 'me');
  const [project, setProject] = useState('');
  const [showClosed, setShowClosed] = useState(false);
  const [drag, setDrag] = useState<number | null>(null);
  const [fwd, setFwd] = useState<Task | null>(null);
  const [over, setOver] = useState<string | null>(null);
  const params: any = { pageSize: 500, projectId: project, statusCategory: showClosed ? undefined : 'OPEN,ACTIVE,WAITING,REVIEW,TESTING,HOSTING' };
  if (who === 'me') params.mine = 1; else if (who) params.assigneeId = who;
  const { data, isLoading } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'kanban', params], queryFn: () => api.get('/tasks', params) });
  const cols = useMemo(() => (lk?.statuses || []).filter((s) => s.active && (showClosed || !['DONE', 'CLOSED'].includes(s.category))), [lk, showClosed]);
  const move = useMutation({
    mutationFn: ({ id, status, reason }: any) => api.patch(`/tasks/${id}/status`, { status, reason, comment: reason }),
    onSuccess: () => { toast.success('Status updated'); qc.invalidateQueries({ queryKey: ['tasks'] }); },
    onError: (e: any) => toast.error(e.message),
  });
  const hosted = useMutation({
    mutationFn: (id: number) => api.post(`/tasks/${id}/hosting-done`, {}),
    onSuccess: () => { toast.success('Hosting completed – back to testing'); qc.invalidateQueries({ queryKey: ['tasks'] }); },
    onError: (e: any) => toast.error(e.message),
  });
  const drop = async (status: string) => {
    setOver(null);
    const t = data?.items.find((x) => x.id === drag);
    setDrag(null);
    if (!t || t.status === status) return;
    const target = lk!.statuses.find((s) => s.key === status)!;
    if (target.category === 'TESTING') {
      if (t.hostingFromCategory === 'TESTING') return hosted.mutate(t.id);
      if (!can('TASK_REVIEW')) return void toast.error('Only a reviewer can forward a task to testing');
      if (t.statusCategory !== 'REVIEW') return void toast.error('Only tasks under review can be forwarded to testing');
      return setFwd(t);
    }
    let reason: string | undefined;
    if (t.statusCategory === 'DONE' || target.category === 'DONE' || target.category === 'CLOSED') {
      const r = await confirmDialog({ title: `Move ${t.code} to “${target.label}”?`, reason: t.statusCategory === 'DONE' ? 'required' : true, reasonLabel: t.statusCategory === 'DONE' ? 'Reason for reopening (mandatory)' : 'Comment' });
      if (!r.ok) return; reason = r.reason;
    }
    move.mutate({ id: t.id, status, reason });
  };
  return (
    <div>
      <PageHeader icon={<KanbanSquare className="h-5 w-5" />} title="Kanban Board" subtitle="Drag cards between columns to change status. Every move is recorded in the task history."
        actions={<>
          <select className="input w-auto" value={who} onChange={(e) => setWho(e.target.value)}>
            {(isManager || can('REPORTS_ALL')) && <option value="">Everyone</option>}<option value="me">My tasks</option>
            {(isManager || can('REPORTS_ALL')) && people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
          </select>
          <select className="input w-auto" value={project} onChange={(e) => setProject(e.target.value)}><option value="">All projects</option>{lk?.projects.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
          <label className="flex items-center gap-1.5 text-sm text-slate-600"><input type="checkbox" className="accent-brand-600" checked={showClosed} onChange={(e) => setShowClosed(e.target.checked)} />Show closed</label>
        </>} />
      <ForwardTestingModal task={fwd} onClose={() => setFwd(null)} />
      {isLoading ? <Loading /> : (
        <div className="flex gap-3 overflow-x-auto pb-4">
          {cols.map((c) => {
            const items = (data?.items || []).filter((t) => t.status === c.key);
            return (
              <div key={c.key} onDragOver={(e) => { e.preventDefault(); setOver(c.key); }} onDragLeave={() => setOver(null)} onDrop={() => drop(c.key)}
                className={cx('flex w-72 shrink-0 flex-col rounded-xl bg-slate-100/80 transition', over === c.key && 'bg-brand-50 ring-2 ring-brand-300')}>
                <div className="flex items-center gap-2 px-3 py-2.5">
                  <span className="h-2.5 w-2.5 rounded-full" style={{ background: c.color }} />
                  <span className="text-sm font-semibold text-slate-700">{c.label}</span>
                  <span className="ml-auto rounded-full bg-white px-2 text-xs text-slate-500">{items.length}</span>
                </div>
                <div className="flex max-h-[calc(100vh-260px)] min-h-[120px] flex-col gap-2 overflow-y-auto px-2 pb-2">
                  {items.map((t) => (
                    <div key={t.id} draggable onDragStart={() => setDrag(t.id)} onDragEnd={() => setDrag(null)}
                      className={cx('cursor-grab rounded-lg border border-slate-200 bg-white p-3 shadow-sm transition hover:shadow-md active:cursor-grabbing', drag === t.id && 'opacity-50', t.isOverdue && 'border-l-4 border-l-rose-500')}>
                      <div className="flex items-center justify-between"><Link to={`/tasks/${t.id}`} className="font-mono text-[11px] font-semibold text-brand-600">{t.code}</Link><PriorityBadge p={t.priority} /></div>
                      <Link to={`/tasks/${t.id}`} className="mt-1 line-clamp-3 block text-sm font-medium text-slate-800 hover:text-brand-700">{t.title}</Link>
                      {t.project && <p className="mt-1 text-[11px] text-slate-400">{t.project.name}</p>}
                      <div className="mt-2 h-1 overflow-hidden rounded-full bg-slate-100"><div className="h-full bg-brand-500" style={{ width: `${t.progress}%` }} /></div>
                      <div className="mt-2 flex items-center gap-2 text-[11px] text-slate-500">
                        <Avatar name={t.assignee?.name || t.legacyAssigneeName || '?'} size="sm" />
                        <span className={cx('flex items-center gap-1', t.isOverdue && 'font-semibold text-rose-600')}>{t.isOverdue ? <AlertTriangle className="h-3 w-3" /> : <Calendar className="h-3 w-3" />}{fmtDate(t.deadline)}</span>
                        <span className="ml-auto">{t.progress}%</span>
                      </div>
                      {(t.statusCategory === 'TESTING' || t.hostingFromCategory === 'TESTING') && t.tester && <p className="mt-1.5 text-[11px] font-medium text-violet-700">Tester: {t.tester.name}</p>}
                      <select className="mt-2 w-full rounded-md border border-slate-200 bg-slate-50 px-1.5 py-1 text-[11px] text-slate-600 lg:hidden" value={t.status} onChange={(e) => { setDrag(t.id); setTimeout(() => drop(e.target.value)); }}>
                        {cols.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}
                      </select>
                    </div>
                  ))}
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
