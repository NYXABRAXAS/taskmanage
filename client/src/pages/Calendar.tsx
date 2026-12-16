import { useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { CalendarDays, ChevronLeft, ChevronRight } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { PageHeader, Loading, useDirectory, cx, Card } from '../components/ui';
import { todayIST, fmtDate } from '../lib/format';
import type { Paged, Task } from '../lib/types';

const pad = (n: number) => String(n).padStart(2, '0');
export default function Calendar() {
  const { isManager, can, settings } = useAuth();
  const [ym, setYm] = useState(todayIST().slice(0, 7));
  const [who, setWho] = useState(isManager || can('REPORTS_ALL') ? '' : 'me');
  const [mode, setMode] = useState<'deadline' | 'start'>('deadline');
  const { data: people } = useDirectory();
  const [y, m] = ym.split('-').map(Number);
  const first = `${ym}-01`; const lastDay = new Date(Date.UTC(y, m, 0)).getUTCDate(); const last = `${ym}-${pad(lastDay)}`;
  const params: any = { pageSize: 500, archived: undefined };
  if (who === 'me') params.mine = 1; else if (who) params.assigneeId = who;
  const { data, isLoading } = useQuery<Paged<Task>>({ queryKey: ['tasks', 'calendar', params], queryFn: () => api.get('/tasks', params) });
  const { data: holidays } = useQuery<any[]>({ queryKey: ['holidays', y], queryFn: () => api.get('/meta/holidays', { year: y }) });
  const byDay = useMemo(() => {
    const map: Record<string, Task[]> = {};
    (data?.items || []).forEach((t) => {
      const d = mode === 'deadline' ? t.deadline : t.startDate;
      if (d && d >= first && d <= last) (map[d] ||= []).push(t);
    });
    return map;
  }, [data, mode, first, last]);
  const hol = Object.fromEntries((holidays || []).map((h) => [h.date, h.name]));
  const startDow = (new Date(`${first}T00:00:00Z`).getUTCDay() + 6) % 7; // Monday first
  const cells: (string | null)[] = [...Array(startDow).fill(null), ...Array.from({ length: lastDay }, (_, i) => `${ym}-${pad(i + 1)}`)];
  while (cells.length % 7) cells.push(null);
  const shift = (n: number) => { const d = new Date(Date.UTC(y, m - 1 + n, 1)); setYm(`${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}`); };
  const today = todayIST();
  const weekend = settings?.weekendDays || [0];
  return (
    <div>
      <PageHeader icon={<CalendarDays className="h-5 w-5" />} title="Calendar" subtitle="Deadlines (revised date if set, otherwise planned end date), holidays and weekends."
        actions={<>
          <div className="flex rounded-lg border border-slate-200 bg-white p-0.5 text-xs">{(['deadline', 'start'] as const).map((x) => <button key={x} onClick={() => setMode(x)} className={cx('rounded-md px-2.5 py-1.5 font-medium', mode === x ? 'bg-slate-900 text-white' : 'text-slate-600')}>{x === 'deadline' ? 'Deadlines' : 'Start dates'}</button>)}</div>
          <select className="input w-auto" value={who} onChange={(e) => setWho(e.target.value)}>{(isManager || can('REPORTS_ALL')) && <option value="">Everyone</option>}<option value="me">My tasks</option>{(isManager || can('REPORTS_ALL')) && people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
        </>} />
      <Card bodyClass="p-0">
        <div className="flex items-center justify-between border-b border-slate-100 px-4 py-3">
          <button className="btn-secondary px-2" onClick={() => shift(-1)}><ChevronLeft className="h-4 w-4" /></button>
          <h2 className="text-base font-semibold">{new Date(`${first}T00:00:00Z`).toLocaleDateString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' })}</h2>
          <div className="flex gap-2"><button className="btn-ghost btn-sm" onClick={() => setYm(today.slice(0, 7))}>Today</button><button className="btn-secondary px-2" onClick={() => shift(1)}><ChevronRight className="h-4 w-4" /></button></div>
        </div>
        {isLoading ? <Loading /> : (
          <div className="grid grid-cols-7">
            {['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map((d) => <div key={d} className="border-b border-slate-100 px-2 py-2 text-center text-[11px] font-semibold uppercase text-slate-500">{d}</div>)}
            {cells.map((d, i) => {
              const dow = d ? new Date(`${d}T00:00:00Z`).getUTCDay() : -1;
              const off = d && (weekend.includes(dow) || hol[d]);
              const list = d ? byDay[d] || [] : [];
              return (
                <div key={i} className={cx('min-h-[110px] border-b border-r border-slate-100 p-1.5', !d && 'bg-slate-50/50', off && 'bg-slate-50', d === today && 'bg-brand-50/50')}>
                  {d && <>
                    <div className="flex items-center justify-between"><span className={cx('flex h-6 w-6 items-center justify-center rounded-full text-xs', d === today ? 'bg-brand-600 font-semibold text-white' : 'text-slate-600')}>{Number(d.slice(8))}</span>{hol[d] && <span className="truncate text-[10px] font-medium text-rose-600" title={hol[d]}>{hol[d]}</span>}</div>
                    <div className="mt-1 space-y-1">
                      {list.slice(0, 4).map((t) => (
                        <Link key={t.id} to={`/tasks/${t.id}`} title={`${t.code} ${t.title} — ${t.assignee?.name || ''}`}
                          className={cx('block truncate rounded px-1.5 py-0.5 text-[11px] font-medium', t.statusCategory === 'DONE' ? 'bg-emerald-50 text-emerald-700 line-through' : t.isOverdue ? 'bg-rose-100 text-rose-700' : 'bg-white text-slate-700 ring-1 ring-slate-200')}
                          style={t.statusCategory !== 'DONE' && !t.isOverdue ? { borderLeft: `3px solid ${t.statusColor}` } : undefined}>{t.code} {t.title}</Link>
                      ))}
                      {list.length > 4 && <Link to={`/tasks?${mode === 'deadline' ? `plannedFrom=${d}&plannedTo=${d}` : `startFrom=${d}&startTo=${d}`}`} className="block text-[10px] text-brand-600">+{list.length - 4} more</Link>}
                    </div>
                  </>}
                </div>
              );
            })}
          </div>
        )}
      </Card>
      {!!holidays?.length && <p className="mt-3 text-xs text-slate-500">Holidays {y}: {holidays.map((h) => `${fmtDate(h.date)} ${h.name}`).join(' · ')}</p>}
    </div>
  );
}
