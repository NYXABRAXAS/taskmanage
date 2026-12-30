import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Users2, Timer, AlertTriangle } from 'lucide-react';
import { api } from '../lib/api';
import { Card, PageHeader, Loading, Avatar, Badge, StatusBadge, cx, Kpi } from '../components/ui';
import { Bars } from '../components/charts';
import { fmtDate, fmtHours } from '../lib/format';

export default function Team() {
  const { data, isLoading } = useQuery<any[]>({ queryKey: ['team'], queryFn: () => api.get('/dashboard/team'), refetchInterval: 60_000 });
  if (isLoading || !data) return <Loading />;
  const people = data.filter((p) => p.role !== 'SUPER_ADMIN' || p.open);
  return (
    <div>
      <PageHeader icon={<Users2 className="h-5 w-5" />} title="Team Management" subtitle="Live workload, availability and today's activity for each team member." />
      <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-4">
        <Kpi label="Team members" value={people.length} />
        <Kpi label="On leave" value={people.filter((p) => p.availability === 'ON_LEAVE').length} tone="amber" />
        <Kpi label="Working now (timer)" value={people.filter((p) => p.timer?.state === 'RUNNING').length} tone="green" />
        <Kpi label="Updated today" value={`${people.filter((p) => p.updatesToday).length}/${people.length}`} tone="blue" />
      </div>
      <Card title="Workload distribution" subtitle="Open tasks and remaining estimated hours per person" className="mb-4">
        <Bars data={people} x="name" xFormatter={(n) => String(n).split(' ')[0]} series={[{ key: 'open', name: 'Open tasks', color: '#6366f1' }, { key: 'overdue', name: 'Overdue', color: '#ef4444' }, { key: 'critical', name: 'High/Critical', color: '#f59e0b' }]} />
      </Card>
      <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        {people.map((p) => (
          <div key={p.id} className="card flex flex-col p-4">
            <div className="flex items-start gap-3">
              <Avatar name={p.name} />
              <div className="min-w-0 flex-1">
                <Link to={`/users/${p.id}`} className="font-semibold text-slate-800 hover:text-brand-700">{p.name}</Link>
                <p className="text-xs text-slate-500">{p.designation} · {p.department}</p>
              </div>
              <Badge tone={p.availability === 'AVAILABLE' ? 'green' : p.availability === 'BUSY' ? 'amber' : 'red'}>{p.availability.replace('_', ' ').toLowerCase()}</Badge>
            </div>
            <div className="mt-3 grid grid-cols-6 gap-1.5 text-center">
              {[['Open', p.open, ''], ['Overdue', p.overdue, 'text-rose-600'], ['Review', p.review, 'text-cyan-600'], ['Testing', p.testing, 'text-violet-600'], ['Hosting', p.hosting, 'text-fuchsia-600'], ['Today', fmtHours(p.hoursToday), 'text-emerald-600']].map(([l, v, c]) => (
                <div key={l as string} className="rounded-lg bg-slate-50 py-1.5"><p className={cx('text-base font-semibold', c as string)}>{v as any}</p><p className="text-[10px] text-slate-500">{l}</p></div>
              ))}
            </div>
            <p className="mt-2 text-xs text-slate-500">Remaining estimate: <b>{fmtHours(p.remainingHours)}</b> · {p.updatesToday ? <span className="text-emerald-600">updated today ✔</span> : <span className="text-amber-600">no update today</span>}</p>
            {p.timer && <p className="mt-1 flex items-center gap-1 text-xs text-emerald-700"><Timer className="h-3.5 w-3.5" />{p.timer.state === 'RUNNING' ? 'Working on' : 'Paused'} {p.timer.task.code}</p>}
            <ul className="mt-3 flex-1 space-y-1.5 border-t border-slate-100 pt-3">
              {p.tasks.slice(0, 5).map((t: any) => (
                <li key={t.id} className="flex items-center gap-2 text-xs">
                  <Link to={`/tasks/${t.id}`} className="font-mono text-brand-600">{t.code}</Link>
                  <span className="flex-1 truncate text-slate-700">{t.title}</span>
                  {t.isOverdue ? <AlertTriangle className="h-3.5 w-3.5 text-rose-500" /> : <span className="text-slate-400">{fmtDate(t.deadline)}</span>}
                  <StatusBadge label={t.statusLabel} color={t.statusColor} />
                </li>
              ))}
              {p.tasks.length > 5 && <li><Link to={`/tasks?assigneeId=${p.id}&view=active`} className="text-xs text-brand-600 hover:underline">+{p.tasks.length - 5} more</Link></li>}
              {!p.tasks.length && <li className="text-xs text-slate-400">No open tasks — available for new work.</li>}
            </ul>
          </div>
        ))}
      </div>
    </div>
  );
}
