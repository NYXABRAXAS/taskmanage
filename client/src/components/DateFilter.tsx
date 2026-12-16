import { cx } from './ui';

export type Range = { preset: string; from?: string; to?: string };
const PRESETS = [
  { v: 'today', l: 'Today' }, { v: 'yesterday', l: 'Yesterday' }, { v: 'week', l: 'This Week' },
  { v: 'month', l: 'This Month' }, { v: 'prev_month', l: 'Previous Month' }, { v: 'custom', l: 'Custom' },
];
export default function DateFilter({ value, onChange }: { value: Range; onChange: (r: Range) => void }) {
  return (
    <div className="flex min-w-0 max-w-full flex-wrap items-center gap-2">
      <div className="flex max-w-full overflow-x-auto rounded-lg border border-slate-200 bg-white p-0.5">
        {PRESETS.map((p) => (
          <button key={p.v} onClick={() => onChange({ ...value, preset: p.v })}
            className={cx('whitespace-nowrap rounded-md px-2.5 py-1.5 text-xs font-medium transition', value.preset === p.v ? 'bg-brand-600 text-white shadow-sm' : 'text-slate-600 hover:bg-slate-100')}>{p.l}</button>
        ))}
      </div>
      {value.preset === 'custom' && (
        <div className="flex items-center gap-1">
          <input type="date" className="input w-auto py-1.5 text-xs" value={value.from || ''} onChange={(e) => onChange({ ...value, from: e.target.value })} />
          <span className="text-xs text-slate-400">to</span>
          <input type="date" className="input w-auto py-1.5 text-xs" value={value.to || ''} onChange={(e) => onChange({ ...value, to: e.target.value })} />
        </div>
      )}
    </div>
  );
}
