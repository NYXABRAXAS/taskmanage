import { useEffect, useRef, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate, Link } from 'react-router-dom';
import { useQuery, useQueryClient, useMutation } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import {
  LayoutDashboard, ListTodo, ListChecks, PlusSquare, NotebookPen, Users2, UserCog, KanbanSquare, CalendarDays, FileText, CalendarRange,
  BarChart3, Bell, ScrollText, Settings, Menu, X, Search, LogOut, KeyRound, Play, Pause, Square, Timer, ChevronDown, CheckCheck,
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { api } from '../lib/api';
import { secs, timeAgo, ROLE_LABEL } from '../lib/format';
import { Avatar, cx, Dropdown, MenuItem, Modal, Field, ConfirmHost } from './ui';

type Nav = { to: string; label: string; icon: any; show: (a: ReturnType<typeof useAuth>) => boolean; badge?: 'notif' };
const NAV: Nav[] = [
  { to: '/', label: 'Dashboard', icon: LayoutDashboard, show: () => true },
  { to: '/my-tasks', label: 'My Tasks', icon: ListTodo, show: () => true },
  { to: '/tasks', label: 'All Tasks', icon: ListChecks, show: (a) => a.isManager || a.can('REPORTS_ALL') },
  { to: '/tasks/new', label: 'Create Task', icon: PlusSquare, show: (a) => a.can('TASK_CREATE') },
  { to: '/updates', label: 'Daily Work Updates', icon: NotebookPen, show: () => true },
  { to: '/team', label: 'Team Management', icon: Users2, show: (a) => a.can('TEAM_VIEW') },
  { to: '/users', label: 'User Management', icon: UserCog, show: (a) => a.can('USERS_MANAGE') },
  { to: '/kanban', label: 'Kanban Board', icon: KanbanSquare, show: () => true },
  { to: '/calendar', label: 'Calendar', icon: CalendarDays, show: () => true },
  { to: '/reports/daily', label: 'Daily Reports', icon: FileText, show: (a) => a.can('REPORTS_ALL') },
  { to: '/reports/monthly', label: 'Monthly Reports', icon: CalendarRange, show: (a) => a.can('REPORTS_ALL') },
  { to: '/analytics', label: 'Productivity Analytics', icon: BarChart3, show: () => true },
  { to: '/notifications', label: 'Notifications', icon: Bell, show: () => true, badge: 'notif' },
  { to: '/audit', label: 'Audit Logs', icon: ScrollText, show: (a) => a.can('AUDIT_VIEW') },
  { to: '/settings', label: 'Settings', icon: Settings, show: (a) => a.can('SETTINGS_MANAGE') },
];

export default function Layout() {
  const auth = useAuth();
  const [open, setOpen] = useState(false);
  const loc = useLocation();
  useEffect(() => setOpen(false), [loc.pathname]);
  const { data: notif } = useQuery<{ unread: number }>({ queryKey: ['notif-count'], queryFn: () => api.get('/notifications/count'), refetchInterval: 30_000 });
  const [pwd, setPwd] = useState(false);
  useEffect(() => { if (auth.user?.mustChangePassword) setPwd(true); }, [auth.user?.mustChangePassword]);

  const sidebar = (
    <div className="sidebar flex h-full flex-col bg-slate-900 text-slate-300">
      <div className="flex h-16 items-center gap-3 border-b border-white/5 px-5">
        <div className="flex h-9 w-9 items-center justify-center rounded-xl bg-gradient-to-br from-brand-500 to-violet-600 font-bold text-white shadow-lg shadow-brand-900/40">P</div>
        <div className="leading-tight">
          <p className="text-sm font-semibold text-white">{auth.settings?.companyShortName || 'PROHORIZON'}</p>
          <p className="text-[11px] text-slate-400">Task & Productivity Portal</p>
        </div>
      </div>
      <nav className="flex-1 space-y-0.5 overflow-y-auto px-3 py-4">
        {NAV.filter((n) => n.show(auth)).map((n) => (
          <NavLink key={n.to} to={n.to} end={n.to === '/' || n.to === '/tasks'}
            className={({ isActive }) => cx('group flex items-center gap-3 rounded-lg px-3 py-2 text-[13px] font-medium transition', isActive ? 'bg-white/10 text-white shadow-inner' : 'text-slate-400 hover:bg-white/5 hover:text-slate-100')}>
            {({ isActive }) => (<>
              <n.icon className={cx('h-[18px] w-[18px]', isActive ? 'text-brand-300' : 'text-slate-500 group-hover:text-slate-300')} />
              <span className="flex-1">{n.label}</span>
              {n.badge === 'notif' && !!notif?.unread && <span className="rounded-full bg-rose-500 px-1.5 text-[10px] font-semibold text-white">{notif.unread > 99 ? '99+' : notif.unread}</span>}
            </>)}
          </NavLink>
        ))}
      </nav>
      <div className="border-t border-white/5 p-3">
        <div className="flex items-center gap-3 rounded-lg bg-white/5 px-3 py-2">
          <Avatar name={auth.user?.name} size="sm" className="ring-slate-800" />
          <div className="min-w-0 flex-1 leading-tight">
            <p className="truncate text-xs font-semibold text-white">{auth.user?.name}</p>
            <p className="truncate text-[10px] text-slate-400">{ROLE_LABEL[auth.user?.role || '']}</p>
          </div>
        </div>
      </div>
    </div>
  );

  return (
    <div className="flex h-full">
      <aside className="hidden w-64 shrink-0 lg:block">{sidebar}</aside>
      {open && (
        <div className="fixed inset-0 z-40 lg:hidden">
          <div className="absolute inset-0 bg-slate-900/60" onClick={() => setOpen(false)} />
          <div className="absolute inset-y-0 left-0 w-72 shadow-2xl">{sidebar}</div>
          <button className="absolute left-[292px] top-4 rounded-full bg-white p-1.5" onClick={() => setOpen(false)}><X className="h-5 w-5" /></button>
        </div>
      )}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-30 flex h-16 items-center gap-3 border-b border-slate-200 bg-white/90 px-4 backdrop-blur sm:px-6 no-print">
          <button className="rounded-lg p-2 text-slate-600 hover:bg-slate-100 lg:hidden" onClick={() => setOpen(true)} aria-label="Menu"><Menu className="h-5 w-5" /></button>
          <GlobalSearch />
          <div className="ml-auto flex items-center gap-2">
            <TimerWidget />
            <NotificationBell unread={notif?.unread || 0} />
            <Dropdown label={
              <button className="flex items-center gap-2 rounded-lg px-1.5 py-1 hover:bg-slate-100">
                <Avatar name={auth.user?.name} />
                <span className="hidden text-left leading-tight md:block"><span className="block text-xs font-semibold text-slate-800">{auth.user?.name}</span><span className="block text-[11px] text-slate-500">{auth.user?.designation || ROLE_LABEL[auth.user?.role || '']}</span></span>
                <ChevronDown className="hidden h-4 w-4 text-slate-400 md:block" />
              </button>}>
              <div className="border-b border-slate-100 px-3 py-2 text-xs text-slate-500">{auth.user?.email}</div>
              <MenuItem icon={<KeyRound className="h-4 w-4" />} onClick={() => setPwd(true)}>Change password</MenuItem>
              <MenuItem icon={<LogOut className="h-4 w-4" />} danger onClick={() => auth.logout()}>Sign out</MenuItem>
            </Dropdown>
          </div>
        </header>
        <main className="flex-1 overflow-y-auto">
          <div className="mx-auto max-w-[1600px] p-4 sm:p-6"><Outlet /></div>
        </main>
      </div>
      <ChangePassword open={pwd} onClose={() => setPwd(false)} forced={!!auth.user?.mustChangePassword} />
      <ConfirmHost />
    </div>
  );
}

function GlobalSearch() {
  const [q, setQ] = useState('');
  const [open, setOpen] = useState(false);
  const nav = useNavigate();
  const ref = useRef<HTMLDivElement>(null);
  const { data } = useQuery<any>({ queryKey: ['gsearch', q], queryFn: () => api.get('/tasks/search/global', { q }), enabled: q.trim().length >= 2 });
  useEffect(() => { const h = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false); }; document.addEventListener('mousedown', h); return () => document.removeEventListener('mousedown', h); }, []);
  useEffect(() => {
    const h = (e: KeyboardEvent) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); ref.current?.querySelector('input')?.focus(); } };
    window.addEventListener('keydown', h); return () => window.removeEventListener('keydown', h);
  }, []);
  const go = (to: string) => { setOpen(false); setQ(''); nav(to); };
  return (
    <div className="relative w-full max-w-md" ref={ref}>
      <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
      <input value={q} onChange={(e) => { setQ(e.target.value); setOpen(true); }} onFocus={() => setOpen(true)}
        onKeyDown={(e) => { if (e.key === 'Enter' && q.trim()) go(`/tasks?q=${encodeURIComponent(q.trim())}`); }}
        placeholder="Search tasks, IDs, people, projects…  (Ctrl+K)" className="input border-slate-200 bg-slate-100/70 pl-9 focus:bg-white" />
      {open && q.trim().length >= 2 && data && (
        <div className="absolute z-40 mt-1 w-full overflow-hidden rounded-xl border border-slate-200 bg-white shadow-xl">
          {data.tasks.length > 0 && <p className="px-3 pt-2 text-[10px] font-semibold uppercase text-slate-400">Tasks</p>}
          {data.tasks.map((t: any) => (
            <button key={t.id} onClick={() => go(`/tasks/${t.id}`)} className="flex w-full items-center gap-2 px-3 py-2 text-left text-sm hover:bg-slate-50">
              <span className="font-mono text-xs text-brand-600">{t.code}</span><span className="flex-1 truncate">{t.title}</span><span className="text-xs text-slate-400">{t.assignee}</span>
            </button>
          ))}
          {data.users.length > 0 && <p className="px-3 pt-2 text-[10px] font-semibold uppercase text-slate-400">People</p>}
          {data.users.map((u: any) => (
            <button key={u.id} onClick={() => go(`/users/${u.id}`)} className="flex w-full items-center gap-2 px-3 py-2 text-left text-sm hover:bg-slate-50"><Avatar name={u.name} size="sm" />{u.name}<span className="text-xs text-slate-400">{u.designation}</span></button>
          ))}
          {data.projects.length > 0 && <p className="px-3 pt-2 text-[10px] font-semibold uppercase text-slate-400">Projects</p>}
          {data.projects.map((p: any) => (
            <button key={p.id} onClick={() => go(`/tasks?projectId=${p.id}`)} className="flex w-full items-center gap-2 px-3 py-2 text-left text-sm hover:bg-slate-50">{p.name}<span className="text-xs text-slate-400">{p.client}</span></button>
          ))}
          <button onClick={() => go(`/tasks?q=${encodeURIComponent(q.trim())}`)} className="w-full border-t border-slate-100 px-3 py-2 text-left text-xs font-medium text-brand-600 hover:bg-slate-50">See all results for “{q}” →</button>
        </div>
      )}
    </div>
  );
}

export function useTimer() {
  return useQuery<any>({ queryKey: ['timer'], queryFn: () => api.get('/time/timer'), refetchInterval: 60_000 });
}
function TimerWidget() {
  const { data: timer } = useTimer();
  const qc = useQueryClient();
  const [tick, setTick] = useState(0);
  const base = useRef({ at: Date.now(), secs: 0 });
  useEffect(() => { if (timer) base.current = { at: Date.now(), secs: timer.elapsedSecs }; }, [timer]);
  useEffect(() => { const i = setInterval(() => setTick((t) => t + 1), 1000); return () => clearInterval(i); }, []);
  const act = useMutation({
    mutationFn: (a: string) => api.post(`/time/timer/${a}`),
    onSuccess: (r: any) => { qc.invalidateQueries({ queryKey: ['timer'] }); qc.invalidateQueries({ queryKey: ['tasks'] }); qc.invalidateQueries({ queryKey: ['task'] }); if (r?.message) toast.success(r.message); },
    onError: (e: any) => toast.error(e.message),
  });
  if (!timer) return null;
  void tick;
  const elapsed = timer.state === 'RUNNING' ? base.current.secs + Math.floor((Date.now() - base.current.at) / 1000) : timer.elapsedSecs;
  return (
    <div className={cx('flex items-center gap-1 rounded-lg border px-2 py-1', timer.state === 'RUNNING' ? 'border-emerald-200 bg-emerald-50' : 'border-amber-200 bg-amber-50')}>
      <Timer className={cx('h-4 w-4', timer.state === 'RUNNING' ? 'animate-pulse text-emerald-600' : 'text-amber-600')} />
      <Link to={`/tasks/${timer.taskId}`} className="hidden max-w-[120px] truncate text-xs font-medium text-slate-700 sm:block" title={timer.task?.title}>{timer.task?.code}</Link>
      <span className="font-mono text-xs tabular-nums text-slate-800">{secs(elapsed)}</span>
      {timer.state === 'RUNNING'
        ? <button title="Pause" className="rounded p-1 hover:bg-white" onClick={() => act.mutate('pause')}><Pause className="h-3.5 w-3.5" /></button>
        : <button title="Resume" className="rounded p-1 hover:bg-white" onClick={() => act.mutate('resume')}><Play className="h-3.5 w-3.5" /></button>}
      <button title="Stop & log time" className="rounded p-1 text-rose-600 hover:bg-white" onClick={() => act.mutate('stop')}><Square className="h-3.5 w-3.5" /></button>
    </div>
  );
}

function NotificationBell({ unread }: { unread: number }) {
  const qc = useQueryClient();
  const nav = useNavigate();
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const { data } = useQuery<any>({ queryKey: ['notifications', 'bell'], queryFn: () => api.get('/notifications', { limit: 12 }), enabled: open });
  useEffect(() => { const h = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false); }; document.addEventListener('mousedown', h); return () => document.removeEventListener('mousedown', h); }, []);
  const readAll = async () => { await api.post('/notifications/read-all'); qc.invalidateQueries({ queryKey: ['notif-count'] }); qc.invalidateQueries({ queryKey: ['notifications'] }); };
  const openItem = async (n: any) => { if (!n.readAt) await api.post(`/notifications/${n.id}/read`); qc.invalidateQueries({ queryKey: ['notif-count'] }); setOpen(false); if (n.link) nav(n.link); };
  return (
    <div className="relative" ref={ref}>
      <button className="relative rounded-lg p-2 text-slate-600 hover:bg-slate-100" onClick={() => setOpen((o) => !o)} aria-label="Notifications">
        <Bell className="h-5 w-5" />
        {unread > 0 && <span className="absolute right-1 top-1 flex h-4 min-w-4 items-center justify-center rounded-full bg-rose-500 px-1 text-[9px] font-bold text-white">{unread > 9 ? '9+' : unread}</span>}
      </button>
      {open && (
        <div className="absolute right-0 z-40 mt-2 w-[360px] max-w-[92vw] overflow-hidden rounded-xl border border-slate-200 bg-white shadow-2xl">
          <div className="flex items-center justify-between border-b border-slate-100 px-4 py-2.5">
            <p className="text-sm font-semibold">Notifications</p>
            <button className="flex items-center gap-1 text-xs text-brand-600 hover:underline" onClick={readAll}><CheckCheck className="h-3.5 w-3.5" />Mark all read</button>
          </div>
          <div className="max-h-96 overflow-y-auto">
            {!data?.items?.length && <p className="px-4 py-8 text-center text-sm text-slate-400">You're all caught up 🎉</p>}
            {data?.items?.map((n: any) => (
              <button key={n.id} onClick={() => openItem(n)} className={cx('flex w-full gap-3 border-b border-slate-50 px-4 py-2.5 text-left hover:bg-slate-50', !n.readAt && 'bg-brand-50/40')}>
                <span className={cx('mt-1.5 h-2 w-2 shrink-0 rounded-full', n.readAt ? 'bg-transparent' : 'bg-brand-500')} />
                <span className="min-w-0 flex-1"><span className="block text-sm font-medium text-slate-800">{n.title}</span>{n.body && <span className="line-clamp-2 block text-xs text-slate-500">{n.body}</span>}<span className="text-[10px] text-slate-400">{timeAgo(n.createdAt)}</span></span>
              </button>
            ))}
          </div>
          <Link to="/notifications" onClick={() => setOpen(false)} className="block border-t border-slate-100 py-2 text-center text-xs font-medium text-brand-600 hover:bg-slate-50">View all notifications</Link>
        </div>
      )}
    </div>
  );
}

function ChangePassword({ open, onClose, forced }: { open: boolean; onClose: () => void; forced: boolean }) {
  const { refresh } = useAuth();
  const [f, setF] = useState({ currentPassword: '', newPassword: '', confirm: '' });
  const m = useMutation({
    mutationFn: () => { if (f.newPassword !== f.confirm) throw new Error('New passwords do not match'); return api.post('/auth/change-password', f); },
    onSuccess: async () => { toast.success('Password changed'); setF({ currentPassword: '', newPassword: '', confirm: '' }); await refresh(); onClose(); },
    onError: (e: any) => toast.error(e.message),
  });
  return (
    <Modal open={open} onClose={forced ? () => {} : onClose} title={forced ? 'Please set a new password' : 'Change password'} subtitle={forced ? 'For security, change the temporary password before continuing.' : undefined} size="sm"
      footer={<>{!forced && <button className="btn-secondary" onClick={onClose}>Cancel</button>}<button className="btn-primary" disabled={m.isPending} onClick={() => m.mutate()}>Update password</button></>}>
      <div className="space-y-3">
        <Field label="Current password" required><input type="password" className="input" value={f.currentPassword} onChange={(e) => setF({ ...f, currentPassword: e.target.value })} autoComplete="current-password" /></Field>
        <Field label="New password" required hint="Minimum 8 characters"><input type="password" className="input" value={f.newPassword} onChange={(e) => setF({ ...f, newPassword: e.target.value })} autoComplete="new-password" /></Field>
        <Field label="Confirm new password" required><input type="password" className="input" value={f.confirm} onChange={(e) => setF({ ...f, confirm: e.target.value })} autoComplete="new-password" /></Field>
      </div>
    </Modal>
  );
}
