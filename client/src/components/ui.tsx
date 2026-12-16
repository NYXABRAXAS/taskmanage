import { useEffect, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import clsx from 'clsx';
import { X, Loader2, Inbox, AlertTriangle, ChevronDown, Check, Search } from 'lucide-react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api';
import { PRIORITY_META, initials } from '../lib/format';
import type { Brief, Lookups } from '../lib/types';

export const cx = clsx;

// ---------------------------------------------------------------- data hooks
export const useLookups = () => useQuery<Lookups>({ queryKey: ['lookups'], queryFn: () => api.get('/meta/lookups'), staleTime: 60_000 });
export const useDirectory = (all = false) => useQuery<Brief[]>({ queryKey: ['directory', all], queryFn: () => api.get('/users/directory', { all: all ? 1 : undefined }), staleTime: 60_000 });

// ---------------------------------------------------------------- layout bits
export function PageHeader({ title, subtitle, actions, icon }: { title: ReactNode; subtitle?: ReactNode; actions?: ReactNode; icon?: ReactNode }) {
  return (
    <div className="mb-5 flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
      <div className="flex items-center gap-3">
        {icon && <div className="hidden h-10 w-10 items-center justify-center rounded-xl bg-brand-50 text-brand-600 sm:flex">{icon}</div>}
        <div>
          <h1 className="text-xl font-semibold tracking-tight text-slate-900">{title}</h1>
          {subtitle && <p className="mt-0.5 text-sm text-slate-500">{subtitle}</p>}
        </div>
      </div>
      {actions && <div className="flex min-w-0 max-w-full flex-wrap items-center gap-2">{actions}</div>}
    </div>
  );
}

export function Card({ title, actions, children, className, bodyClass, subtitle }: { title?: ReactNode; subtitle?: ReactNode; actions?: ReactNode; children: ReactNode; className?: string; bodyClass?: string }) {
  return (
    <section className={cx('card', className)}>
      {(title || actions) && (
        <header className="flex items-center justify-between gap-3 border-b border-slate-100 px-4 py-3">
          <div>
            <h3 className="text-sm font-semibold text-slate-800">{title}</h3>
            {subtitle && <p className="text-xs text-slate-500">{subtitle}</p>}
          </div>
          {actions && <div className="flex items-center gap-2">{actions}</div>}
        </header>
      )}
      <div className={cx('p-4', bodyClass)}>{children}</div>
    </section>
  );
}

export function Spinner({ className }: { className?: string }) { return <Loader2 className={cx('animate-spin text-brand-600', className || 'h-5 w-5')} />; }
export function Loading({ label = 'Loading…' }: { label?: string }) {
  return <div className="flex items-center justify-center gap-2 py-16 text-sm text-slate-500"><Spinner /> {label}</div>;
}
export function Empty({ title = 'Nothing here yet', hint, icon }: { title?: string; hint?: ReactNode; icon?: ReactNode }) {
  return (
    <div className="flex flex-col items-center justify-center py-12 text-center">
      <div className="mb-3 flex h-12 w-12 items-center justify-center rounded-full bg-slate-100 text-slate-400">{icon || <Inbox className="h-6 w-6" />}</div>
      <p className="text-sm font-medium text-slate-700">{title}</p>
      {hint && <p className="mt-1 max-w-sm text-xs text-slate-500">{hint}</p>}
    </div>
  );
}
export function ErrorBox({ error }: { error: any }) {
  if (!error) return null;
  return <div className="flex items-start gap-2 rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-sm text-rose-700"><AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />{error.message || String(error)}</div>;
}

// ---------------------------------------------------------------- badges
export function StatusBadge({ label, color, className }: { label: string; color?: string; className?: string }) {
  const c = color || '#64748b';
  return (
    <span className={cx('chip whitespace-nowrap', className)} style={{ backgroundColor: `${c}1a`, color: c, boxShadow: `inset 0 0 0 1px ${c}40` }}>
      <span className="h-1.5 w-1.5 rounded-full" style={{ backgroundColor: c }} />{label}
    </span>
  );
}
export function PriorityBadge({ p }: { p: string }) {
  const m = PRIORITY_META[p] || PRIORITY_META.MEDIUM;
  return <span className={cx('chip', m.cls)}><span className={cx('h-1.5 w-1.5 rounded-full', m.dot)} />{m.label}</span>;
}
export function Badge({ children, tone = 'slate', className }: { children: ReactNode; tone?: 'slate' | 'green' | 'red' | 'amber' | 'blue' | 'violet' | 'brand'; className?: string }) {
  const t = { slate: 'bg-slate-100 text-slate-700', green: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200', red: 'bg-rose-50 text-rose-700 ring-1 ring-rose-200', amber: 'bg-amber-50 text-amber-800 ring-1 ring-amber-200', blue: 'bg-sky-50 text-sky-700 ring-1 ring-sky-200', violet: 'bg-violet-50 text-violet-700 ring-1 ring-violet-200', brand: 'bg-brand-50 text-brand-700 ring-1 ring-brand-200' }[tone];
  return <span className={cx('chip', t, className)}>{children}</span>;
}
export function Avatar({ name, size = 'md', className }: { name?: string; size?: 'sm' | 'md' | 'lg'; className?: string }) {
  const palette = ['bg-indigo-500', 'bg-emerald-500', 'bg-sky-500', 'bg-amber-500', 'bg-rose-500', 'bg-violet-500', 'bg-teal-500', 'bg-fuchsia-500'];
  const i = (name || '').split('').reduce((s, c) => s + c.charCodeAt(0), 0) % palette.length;
  const sz = { sm: 'h-6 w-6 text-[10px]', md: 'h-8 w-8 text-xs', lg: 'h-11 w-11 text-sm' }[size];
  return <span title={name} className={cx('inline-flex shrink-0 items-center justify-center rounded-full font-semibold text-white ring-2 ring-white', palette[i], sz, className)}>{initials(name)}</span>;
}
export function Progress({ value, className, tone }: { value: number; className?: string; tone?: string }) {
  const v = Math.max(0, Math.min(100, value || 0));
  const color = tone || (v >= 100 ? 'bg-emerald-500' : v >= 60 ? 'bg-brand-500' : v >= 30 ? 'bg-sky-500' : 'bg-amber-500');
  return (
    <div className={cx('flex items-center gap-2', className)}>
      <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-slate-100"><div className={cx('h-full rounded-full transition-all', color)} style={{ width: `${v}%` }} /></div>
      <span className="w-8 text-right text-xs tabular-nums text-slate-500">{v}%</span>
    </div>
  );
}

// ---------------------------------------------------------------- KPI
export function Kpi({ label, value, icon, tone = 'brand', hint, onClick }: { label: string; value: ReactNode; icon?: ReactNode; tone?: 'brand' | 'green' | 'red' | 'amber' | 'blue' | 'violet' | 'slate' | 'cyan'; hint?: ReactNode; onClick?: () => void }) {
  const t = { brand: 'bg-brand-50 text-brand-600', green: 'bg-emerald-50 text-emerald-600', red: 'bg-rose-50 text-rose-600', amber: 'bg-amber-50 text-amber-600', blue: 'bg-sky-50 text-sky-600', violet: 'bg-violet-50 text-violet-600', slate: 'bg-slate-100 text-slate-600', cyan: 'bg-cyan-50 text-cyan-600' }[tone];
  return (
    <button type="button" onClick={onClick} disabled={!onClick} className={cx('card group flex w-full items-start gap-3 p-4 text-left transition', onClick && 'hover:-translate-y-0.5 hover:border-brand-200 hover:shadow-md')}>
      {icon && <div className={cx('flex h-10 w-10 shrink-0 items-center justify-center rounded-xl', t)}>{icon}</div>}
      <div className="min-w-0">
        <p className="truncate text-xs font-medium text-slate-500">{label}</p>
        <p className="mt-0.5 text-2xl font-semibold tracking-tight text-slate-900 tabular-nums">{value}</p>
        {hint && <p className="mt-0.5 text-[11px] text-slate-400">{hint}</p>}
      </div>
    </button>
  );
}

// ---------------------------------------------------------------- forms
export function Field({ label, children, hint, required, className, error }: { label: string; children: ReactNode; hint?: ReactNode; required?: boolean; className?: string; error?: string }) {
  return (
    <label className={cx('block', className)}>
      <span className="label">{label}{required && <span className="text-rose-500"> *</span>}</span>
      {children}
      {hint && !error && <span className="mt-1 block text-[11px] text-slate-400">{hint}</span>}
      {error && <span className="mt-1 block text-[11px] text-rose-600">{error}</span>}
    </label>
  );
}

// ---------------------------------------------------------------- modal / drawer
export function Modal({ open, onClose, title, children, footer, size = 'md', subtitle }: { open: boolean; onClose: () => void; title: ReactNode; subtitle?: ReactNode; children: ReactNode; footer?: ReactNode; size?: 'sm' | 'md' | 'lg' | 'xl' }) {
  useEffect(() => {
    if (!open) return;
    const h = (e: KeyboardEvent) => e.key === 'Escape' && onClose();
    window.addEventListener('keydown', h); document.body.style.overflow = 'hidden';
    return () => { window.removeEventListener('keydown', h); document.body.style.overflow = ''; };
  }, [open, onClose]);
  if (!open) return null;
  const w = { sm: 'max-w-md', md: 'max-w-xl', lg: 'max-w-3xl', xl: 'max-w-5xl' }[size];
  return createPortal(
    <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-900/50 p-0 backdrop-blur-[2px] sm:items-center sm:p-4" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <div className={cx('flex max-h-[94vh] w-full flex-col rounded-t-2xl bg-white shadow-2xl sm:rounded-2xl', w)}>
        <div className="flex items-start justify-between gap-4 border-b border-slate-100 px-5 py-4">
          <div><h2 className="text-base font-semibold text-slate-900">{title}</h2>{subtitle && <p className="text-xs text-slate-500">{subtitle}</p>}</div>
          <button className="rounded-lg p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-600" onClick={onClose} aria-label="Close"><X className="h-5 w-5" /></button>
        </div>
        <div className="flex-1 overflow-y-auto px-5 py-4">{children}</div>
        {footer && <div className="flex flex-wrap justify-end gap-2 border-t border-slate-100 bg-slate-50/60 px-5 py-3 rounded-b-2xl">{footer}</div>}
      </div>
    </div>,
    document.body,
  );
}

/** Promise-based confirm/prompt dialog */
type ConfirmOpts = { title: string; message?: ReactNode; confirmText?: string; danger?: boolean; reason?: boolean | 'required'; reasonLabel?: string };
let confirmImpl: ((o: ConfirmOpts) => Promise<{ ok: boolean; reason?: string }>) | null = null;
export const confirmDialog = (o: ConfirmOpts) => confirmImpl!(o);
export function ConfirmHost() {
  const [state, setState] = useState<(ConfirmOpts & { resolve: (v: { ok: boolean; reason?: string }) => void }) | null>(null);
  const [reason, setReason] = useState('');
  confirmImpl = (o) => new Promise((resolve) => { setReason(''); setState({ ...o, resolve }); });
  if (!state) return null;
  const close = (ok: boolean) => { state.resolve({ ok, reason: reason.trim() || undefined }); setState(null); };
  const needReason = state.reason === 'required';
  return (
    <Modal open onClose={() => close(false)} title={state.title} size="sm"
      footer={<><button className="btn-secondary" onClick={() => close(false)}>Cancel</button><button className={state.danger ? 'btn-danger' : 'btn-primary'} disabled={needReason && reason.trim().length < 3} onClick={() => close(true)}>{state.confirmText || 'Confirm'}</button></>}>
      {state.message && <div className="text-sm text-slate-600">{state.message}</div>}
      {state.reason && (
        <Field label={state.reasonLabel || 'Reason'} required={needReason} className="mt-3">
          <textarea autoFocus className="input min-h-[80px]" value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Enter the reason…" />
        </Field>
      )}
    </Modal>
  );
}

// ---------------------------------------------------------------- tabs
export function Tabs<T extends string>({ value, onChange, tabs, className }: { value: T; onChange: (v: T) => void; tabs: { value: T; label: ReactNode; count?: number }[]; className?: string }) {
  return (
    <div className={cx('flex gap-1 overflow-x-auto border-b border-slate-200', className)}>
      {tabs.map((t) => (
        <button key={t.value} onClick={() => onChange(t.value)} className={cx('-mb-px flex items-center gap-1.5 whitespace-nowrap border-b-2 px-3 py-2 text-sm font-medium transition', value === t.value ? 'border-brand-600 text-brand-700' : 'border-transparent text-slate-500 hover:text-slate-700')}>
          {t.label}{t.count !== undefined && <span className={cx('rounded-full px-1.5 text-[10px]', value === t.value ? 'bg-brand-100 text-brand-700' : 'bg-slate-100 text-slate-500')}>{t.count}</span>}
        </button>
      ))}
    </div>
  );
}

// ---------------------------------------------------------------- multi user picker
export function UserPicker({ value, onChange, multiple, placeholder = 'Select…', exclude = [], disabled, users: given }: { value: number[]; onChange: (ids: number[]) => void; multiple?: boolean; placeholder?: string; exclude?: number[]; disabled?: boolean; users?: Brief[] }) {
  const { data } = useDirectory();
  const users = (given || data || []).filter((u) => !exclude.includes(u.id));
  const [open, setOpen] = useState(false);
  const [q, setQ] = useState('');
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { const h = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false); }; document.addEventListener('mousedown', h); return () => document.removeEventListener('mousedown', h); }, []);
  const selected = (given || data || []).filter((u) => value.includes(u.id));
  const list = users.filter((u) => `${u.name} ${u.employeeId} ${u.designation}`.toLowerCase().includes(q.toLowerCase()));
  const toggle = (id: number) => {
    if (multiple) onChange(value.includes(id) ? value.filter((x) => x !== id) : [...value, id]);
    else { onChange(value[0] === id ? [] : [id]); setOpen(false); }
  };
  return (
    <div className="relative" ref={ref}>
      <button type="button" disabled={disabled} onClick={() => setOpen((o) => !o)} className="input flex min-h-[38px] items-center justify-between gap-2 text-left">
        <span className="flex flex-wrap gap-1">
          {selected.length ? selected.map((u) => <span key={u.id} className="chip bg-brand-50 text-brand-700">{u.name}</span>) : <span className="text-slate-400">{placeholder}</span>}
        </span>
        <ChevronDown className="h-4 w-4 shrink-0 text-slate-400" />
      </button>
      {open && (
        <div className="absolute z-30 mt-1 w-full rounded-lg border border-slate-200 bg-white shadow-lg">
          <div className="flex items-center gap-2 border-b border-slate-100 px-2"><Search className="h-4 w-4 text-slate-400" /><input autoFocus className="w-full py-2 text-sm outline-none" placeholder="Search people…" value={q} onChange={(e) => setQ(e.target.value)} /></div>
          <div className="max-h-60 overflow-y-auto py-1">
            {!list.length && <p className="px-3 py-2 text-xs text-slate-400">No matches</p>}
            {list.map((u) => (
              <button type="button" key={u.id} onClick={() => toggle(u.id)} className="flex w-full items-center gap-2 px-3 py-1.5 text-left text-sm hover:bg-slate-50">
                <Avatar name={u.name} size="sm" />
                <span className="flex-1"><span className="font-medium text-slate-700">{u.name}</span> <span className="text-xs text-slate-400">{u.designation}</span>
                  {u.availability === 'ON_LEAVE' && <span className="ml-1 chip bg-amber-50 text-amber-700">On leave</span>}</span>
                {value.includes(u.id) && <Check className="h-4 w-4 text-brand-600" />}
              </button>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}

export function Pagination({ page, pageSize, total, onPage, onPageSize }: { page: number; pageSize: number; total: number; onPage: (p: number) => void; onPageSize?: (n: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return (
    <div className="flex flex-col items-center justify-between gap-2 border-t border-slate-100 px-4 py-3 text-xs text-slate-500 sm:flex-row">
      <span>Showing {total ? (page - 1) * pageSize + 1 : 0}–{Math.min(total, page * pageSize)} of {total}</span>
      <div className="flex items-center gap-2">
        {onPageSize && <select className="input w-auto py-1 text-xs" value={pageSize} onChange={(e) => onPageSize(Number(e.target.value))}>{[10, 25, 50, 100, 250].map((n) => <option key={n} value={n}>{n} / page</option>)}</select>}
        <button className="btn-secondary btn-sm" disabled={page <= 1} onClick={() => onPage(page - 1)}>Prev</button>
        <span className="tabular-nums">{page} / {pages}</span>
        <button className="btn-secondary btn-sm" disabled={page >= pages} onClick={() => onPage(page + 1)}>Next</button>
      </div>
    </div>
  );
}

export function Dropdown({ label, children, align = 'right', className }: { label: ReactNode; children: ReactNode; align?: 'left' | 'right'; className?: string }) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { const h = (e: MouseEvent) => { if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false); }; document.addEventListener('mousedown', h); return () => document.removeEventListener('mousedown', h); }, []);
  return (
    <div className={cx('relative', className)} ref={ref}>
      <span onClick={() => setOpen((o) => !o)}>{label}</span>
      {open && <div onClick={() => setOpen(false)} className={cx('absolute z-40 mt-1 min-w-[200px] rounded-lg border border-slate-200 bg-white py-1 shadow-xl', align === 'right' ? 'right-0' : 'left-0')}>{children}</div>}
    </div>
  );
}
export function MenuItem({ onClick, children, danger, icon }: { onClick?: () => void; children: ReactNode; danger?: boolean; icon?: ReactNode }) {
  return <button type="button" onClick={onClick} className={cx('flex w-full items-center gap-2 px-3 py-2 text-left text-sm hover:bg-slate-50', danger ? 'text-rose-600' : 'text-slate-700')}>{icon}{children}</button>;
}
