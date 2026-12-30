import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { FileText, FileSpreadsheet, FileDown, MessageCircle, Copy, ExternalLink, Users, ChevronLeft, ChevronRight, AlertTriangle, CalendarCheck, Info } from 'lucide-react';
import { api, download } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Kpi, Empty, Avatar, Badge, Tabs, Modal, useLookups, ErrorBox, cx, Progress } from '../components/ui';
import { fmtDate, fmtHours, todayIST, addDays } from '../lib/format';

export default function DailyReports() {
  const [date, setDate] = useState(todayIST());
  const [dept, setDept] = useState('');
  const [tab, setTab] = useState<'employees' | 'tasks' | 'lists'>('employees');
  const [wa, setWa] = useState(false);
  const { data: lk } = useLookups();
  const { data: r, isLoading, error, isFetching } = useQuery<any>({ queryKey: ['daily-report', date, dept], queryFn: () => api.get('/reports/daily', { date, departmentId: dept }) });
  const exp = (format: string) => toast.promise(download('/reports/daily/export', { date, departmentId: dept, format }), { loading: 'Preparing file…', success: 'Downloaded', error: (e) => e.message });
  const s = r?.summary;
  return (
    <div>
      <PageHeader icon={<FileText className="h-5 w-5" />} title="Daily Task Report" subtitle="Built from that day's activity records (updates, time entries, status history) — not just current task status."
        actions={<>
          <button className="btn-whatsapp" onClick={() => setWa(true)} disabled={!r}><MessageCircle className="h-4 w-4" />Generate WhatsApp Daily Report</button>
          <button className="btn-secondary" onClick={() => exp('pdf')}><FileDown className="h-4 w-4" />PDF</button>
          <button className="btn-secondary" onClick={() => exp('xlsx')}><FileSpreadsheet className="h-4 w-4" />Excel</button>
          <button className="btn-ghost" onClick={() => exp('csv')}>CSV</button>
        </>} />
      <div className="card mb-4 flex flex-wrap items-center gap-2 p-3">
        <button className="btn-secondary px-2" onClick={() => setDate(addDays(date, -1))}><ChevronLeft className="h-4 w-4" /></button>
        <input type="date" className="input w-auto" value={date} max={todayIST()} onChange={(e) => e.target.value && setDate(e.target.value)} />
        <button className="btn-secondary px-2" disabled={date >= todayIST()} onClick={() => setDate(addDays(date, 1))}><ChevronRight className="h-4 w-4" /></button>
        <button className="btn-ghost btn-sm" onClick={() => setDate(todayIST())}>Today</button>
        <select className="input w-auto" value={dept} onChange={(e) => setDept(e.target.value)}><option value="">All departments</option>{lk?.departments.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
        <span className="ml-auto text-sm font-medium text-slate-700">{r?.prettyDate}{isFetching && <span className="ml-2 text-xs text-slate-400">refreshing…</span>}</span>
      </div>
      <ErrorBox error={error} />
      {isLoading || !s ? <Loading /> : (
        <>
          <h3 className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500">Management summary</h3>
          <div className="grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-5">
            <Kpi label="Active employees" value={s.totalActiveEmployees} hint={`${s.employeesReported} reported`} tone="slate" />
            <Kpi label="Tasks assigned" value={s.totalTasksAssigned} tone="violet" />
            <Kpi label="Completed today" value={s.completedToday} tone="green" />
            <Kpi label="In progress" value={s.inProgress} tone="blue" />
            <Kpi label="Under review" value={s.underReview} tone="cyan" />
            <Kpi label="Testing pending" value={s.testingPending} tone="violet" />
            <Kpi label="Hosting pending" value={s.hostingPending} tone="violet" />
            <Kpi label="Pending" value={s.pending} tone="amber" hint={s.onHold ? `+${s.onHold} on hold` : undefined} />
            <Kpi label="Overdue" value={s.overdue} tone="red" />
            <Kpi label="Working hours" value={fmtHours(s.totalHours)} tone="cyan" />
            <Kpi label="Overall completion" value={`${s.overallCompletionPct}%`} hint="avg progress of active tasks" />
          </div>
          <Tabs value={tab} onChange={setTab} className="mb-3 mt-5" tabs={[{ value: 'employees', label: 'Employee-wise', count: r.employees.length }, { value: 'tasks', label: 'Task-wise', count: r.tasks.length }, { value: 'lists', label: 'Assigned / Completed / Pending / Delayed / Tomorrow' }]} />
          {tab === 'employees' && (
            <div className="grid gap-3 lg:grid-cols-2">
              {r.employees.map((e: any) => (
                <div key={e.userId} className={cx('card p-4', e.noUpdate && 'border-amber-200')}>
                  <div className="flex items-start gap-3">
                    <Avatar name={e.name} />
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2"><Link to={`/users/${e.userId}`} className="font-semibold text-slate-800 hover:text-brand-700">{e.name}</Link><span className="text-xs text-slate-400">{e.designation}</span>{e.noUpdate && <Badge tone="amber">No update submitted</Badge>}</div>
                      <div className="mt-2 grid grid-cols-4 gap-1.5 text-center sm:grid-cols-10">
                        {[['Assigned', e.totalAssigned, ''], ['Done', e.completedToday, 'text-emerald-600'], ['In prog.', e.inProgress, 'text-sky-600'], ['Review', e.underReview, 'text-cyan-600'], ['Testing', e.testingPending, 'text-violet-600'], ['Hosting', e.hostingPending, 'text-fuchsia-600'], ['Pending', e.pending, 'text-amber-600'], ['On hold', e.onHold, 'text-violet-600'], ['Overdue', e.overdue, 'text-rose-600'], ['Hours', fmtHours(e.hours), 'text-slate-800']].map(([l, v, c]) => (
                          <div key={l as string} className="rounded-lg bg-slate-50 py-1.5"><p className={cx('text-base font-semibold tabular-nums', c as string)}>{v as any}</p><p className="text-[10px] text-slate-500">{l}</p></div>
                        ))}
                      </div>
                    </div>
                  </div>
                  {e.workSummary.length > 0 && (
                    <div className="mt-3"><p className="text-[11px] font-semibold uppercase text-slate-400">Daily work summary</p>
                      <ul className="mt-1 space-y-1">{e.workSummary.map((w: any, i: number) => <li key={i} className="text-sm text-slate-700"><span className="font-mono text-xs text-brand-600">{w.taskCode}</span> {w.summary} <span className="text-xs text-slate-400">({w.progress}% · {fmtHours(w.hours)})</span></li>)}</ul></div>
                  )}
                  {e.blockers.length > 0 && <div className="mt-2 rounded-md bg-amber-50 px-2.5 py-1.5 text-xs text-amber-800"><b>Blockers:</b> {e.blockers.map((b: any) => `${b.taskCode}: ${b.blocker}`).join(' · ')}</div>}
                  {e.nextDay.length > 0 && <div className="mt-2 rounded-md bg-sky-50 px-2.5 py-1.5 text-xs text-sky-800"><b>Next day:</b> {e.nextDay.map((n: any) => n.plan).join(' · ')}</div>}
                </div>
              ))}
            </div>
          )}
          {tab === 'tasks' && (
            <Card bodyClass="p-0">
              {!r.tasks.length ? <Empty title="No task activity recorded for this date" /> : (
                <div className="overflow-x-auto">
                  <table className="min-w-full text-sm">
                    <thead className="bg-slate-50/80"><tr>{['Task ID', 'Employee', 'Task Description', 'Status', 'Planned End', 'Completed On', "Today's Progress", '%', 'Hours Today', 'Delay', 'Remarks'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
                    <tbody className="divide-y divide-slate-100">
                      {r.tasks.map((t: any) => (
                        <tr key={t.taskId} className={cx(t.completedToday && 'bg-emerald-50/40', t.overdue && !t.completedToday && 'bg-rose-50/30')}>
                          <td className="td whitespace-nowrap"><Link to={`/tasks/${t.taskId}`} className="font-mono text-xs font-semibold text-brand-600">{t.code}</Link></td>
                          <td className="td whitespace-nowrap">{t.employees}</td>
                          <td className="td min-w-[220px]">{t.title}{t.assignedToday && <Badge tone="violet" className="ml-1">new</Badge>}</td>
                          <td className="td whitespace-nowrap"><Badge tone={t.completedToday ? 'green' : t.overdue ? 'red' : 'slate'}>{t.status}</Badge></td>
                          <td className="td whitespace-nowrap">{fmtDate(t.plannedEndDate)}</td>
                          <td className="td whitespace-nowrap">{fmtDate(t.actualCompletionDate)}</td>
                          <td className="td min-w-[220px] text-xs text-slate-700">{t.todayProgress || '—'}</td>
                          <td className="td min-w-[90px]"><Progress value={t.progress} /></td>
                          <td className="td tabular-nums">{fmtHours(t.hoursToday)}</td>
                          <td className={cx('td tabular-nums', t.delayDays && 'font-semibold text-rose-600')}>{t.delayDays || ''}</td>
                          <td className="td max-w-[220px] text-xs text-slate-500">{t.remarks}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </Card>
          )}
          {tab === 'lists' && (
            <div className="grid gap-4 lg:grid-cols-2">
              <ListCard title="What was assigned today" items={r.assignedToday} empty="Nothing new assigned" />
              <ListCard title="What was completed today" items={r.completedToday} tone="green" empty="No completions recorded on this date" />
              <ListCard title="Work currently in progress" items={r.inProgress} empty="—" />
              <ListCard title="Under review" items={r.underReview} empty="Nothing waiting for review" />
              <ListCard title="Testing pending" items={r.testingPending} empty="Nothing waiting for testing" showTester />
              <ListCard title="Hosting pending" items={r.hostingPending} empty="Nothing waiting for hosting" showTester />
              <ListCard title="Which tasks are delayed" items={r.delayed} tone="red" empty="No delayed tasks 🎉" showDelay />
              <Card title="What is pending & why" bodyClass="p-0" className="lg:col-span-2">
                {!r.pending.length ? <Empty title="Nothing pending" /> : <ul className="divide-y divide-slate-100">{r.pending.map((p: any) => (
                  <li key={p.taskId} className="flex flex-wrap items-start gap-2 px-4 py-2 text-sm"><Link to={`/tasks/${p.taskId}`} className="font-mono text-xs text-brand-600">{p.code}</Link><span className="min-w-[200px] flex-1">{p.title} <span className="text-xs text-slate-400">· {p.employees}</span></span><Badge>{p.status}</Badge><span className="w-full text-xs text-amber-800 sm:w-auto sm:max-w-[45%]">{p.reason}</span></li>
                ))}</ul>}
              </Card>
              <Card title="What employees plan to complete tomorrow" className="lg:col-span-2">
                {!r.tomorrow.length ? <p className="text-sm text-slate-400">No next-day plans were entered in today's updates.</p> : <ul className="space-y-1.5">{r.tomorrow.map((t: any, i: number) => <li key={i} className="flex gap-2 text-sm"><CalendarCheck className="mt-0.5 h-4 w-4 text-sky-500" /><span><b className="font-medium">{t.employee}</b> <span className="font-mono text-xs text-brand-600">{t.taskCode}</span> — {t.plan}</span></li>)}</ul>}
              </Card>
            </div>
          )}
        </>
      )}
      <WhatsAppModal open={wa} onClose={() => setWa(false)} date={date} dept={dept} />
    </div>
  );
}

function ListCard({ title, items, tone, empty, showDelay, showTester }: { title: string; items: any[]; tone?: any; empty: string; showDelay?: boolean; showTester?: boolean }) {
  return (
    <Card title={title} actions={<Badge tone={tone}>{items.length}</Badge>} bodyClass="p-0">
      {!items.length ? <p className="px-4 py-6 text-center text-sm text-slate-400">{empty}</p> : (
        <ul className="max-h-80 divide-y divide-slate-100 overflow-y-auto">{items.map((t) => (
          <li key={t.taskId} className="flex items-center gap-2 px-4 py-2 text-sm"><Link to={`/tasks/${t.taskId}`} className="font-mono text-xs text-brand-600">{t.code}</Link><span className="flex-1 truncate">{t.title}</span><span className="text-xs text-slate-400">{t.employees}</span>{showTester && <Badge tone="violet">Tester: {t.tester || '—'}</Badge>}{showDelay && <Badge tone="red"><AlertTriangle className="h-3 w-3" />{t.delayDays}d</Badge>}</li>
        ))}</ul>
      )}
    </Card>
  );
}

/** WhatsApp sharing works through WhatsApp's official share links (wa.me / web.whatsapp.com). No message is sent automatically. */
function WhatsAppModal({ open, onClose, date, dept }: { open: boolean; onClose: () => void; date: string; dept: string }) {
  const { settings } = useAuth();
  const [text, setText] = useState('');
  const [includeZero, setIncludeZero] = useState(false);
  const { data, isFetching, error, refetch } = useQuery<any>({ queryKey: ['wa', date, dept, includeZero], queryFn: () => api.get('/reports/daily/whatsapp', { date, departmentId: dept, includeZero: includeZero ? 1 : undefined }), enabled: open });
  useEffect(() => { if (data?.text) setText(data.text); }, [data]);
  const copy = async () => {
    try { await navigator.clipboard.writeText(text); toast.success('Report copied to clipboard'); }
    catch { const ta = document.createElement('textarea'); ta.value = text; document.body.appendChild(ta); ta.select(); document.execCommand('copy'); ta.remove(); toast.success('Report copied'); }
  };
  const enc = encodeURIComponent(text);
  const tooLong = enc.length > 7000;
  const share = (target: 'app' | 'web' | 'contact') => {
    const num = (settings?.whatsappManagementNumber || '').replace(/[^0-9]/g, '');
    const url = target === 'contact' && num ? `https://wa.me/${num}?text=${enc}` : target === 'web' ? `https://web.whatsapp.com/send?text=${enc}` : `https://wa.me/?text=${enc}`;
    window.open(url, '_blank', 'noopener');
  };
  const openGroup = async () => { await copy(); window.open(settings!.whatsappGroupLink, '_blank', 'noopener'); toast('Group opened — paste the report (Ctrl+V) and send.', { icon: '📋' }); };
  const exp = (format: string) => toast.promise(download('/reports/daily/export', { date, departmentId: dept, format }), { loading: 'Preparing…', success: 'Downloaded', error: (e) => e.message });
  return (
    <Modal open={open} onClose={onClose} size="xl" title={<span className="flex items-center gap-2"><MessageCircle className="h-5 w-5 text-[#25D366]" />WhatsApp Daily Report</span>} subtitle={`${fmtDate(date)} — all figures are fetched live from the database. Edit freely before sharing.`}
      footer={<>
        <button className="btn-secondary" onClick={() => exp('pdf')}><FileDown className="h-4 w-4" />Download PDF</button>
        <button className="btn-secondary" onClick={() => exp('xlsx')}><FileSpreadsheet className="h-4 w-4" />Download Excel</button>
        <span className="flex-1" />
        <button className="btn-secondary" onClick={copy} disabled={!text}><Copy className="h-4 w-4" />Copy to Clipboard</button>
        {settings?.whatsappGroupLink && <button className="btn-secondary" onClick={openGroup} disabled={!text}><Users className="h-4 w-4" />Copy & open group</button>}
        {settings?.whatsappManagementNumber && <button className="btn-secondary" onClick={() => share('contact')} disabled={!text}><ExternalLink className="h-4 w-4" />Send to management</button>}
        <button className="btn-secondary" onClick={() => share('web')} disabled={!text}>WhatsApp Web</button>
        <button className="btn-whatsapp" onClick={() => share('app')} disabled={!text}><MessageCircle className="h-4 w-4" />Share on WhatsApp</button>
      </>}>
      <ErrorBox error={error} />
      <div className="grid gap-4 lg:grid-cols-2">
        <div>
          <div className="mb-1 flex items-center justify-between">
            <span className="label">Message (editable)</span>
            <div className="flex items-center gap-3 text-xs">
              <label className="flex items-center gap-1 text-slate-600"><input type="checkbox" className="accent-brand-600" checked={includeZero} onChange={(e) => setIncludeZero(e.target.checked)} />Include employees with no tasks</label>
              <button className="text-brand-600 hover:underline" onClick={() => refetch()}>{isFetching ? 'Regenerating…' : 'Regenerate'}</button>
            </div>
          </div>
          <textarea className="input h-[55vh] font-mono text-[12.5px] leading-relaxed" value={text} onChange={(e) => setText(e.target.value)} />
          <p className="mt-1 text-[11px] text-slate-400">{text.length} characters · *bold* and _italic_ use WhatsApp formatting{tooLong && ' · long message: if the share link fails, use Copy and paste into WhatsApp'}</p>
        </div>
        <div>
          <span className="label">Preview</span>
          <div className="h-[55vh] overflow-y-auto rounded-xl bg-[#efeae2] p-4">
            <div className="ml-auto max-w-[95%] whitespace-pre-wrap rounded-lg rounded-tr-none bg-[#d9fdd3] px-3 py-2 text-[13px] leading-relaxed text-slate-800 shadow-sm" dangerouslySetInnerHTML={{ __html: waFormat(text) }} />
          </div>
          <p className="mt-2 flex items-start gap-1.5 text-[11px] text-slate-500"><Info className="mt-0.5 h-3.5 w-3.5 shrink-0" />Sharing opens WhatsApp with the text pre-filled; you choose the chat and press send. Direct posting to a group requires an approved WhatsApp Business API integration{settings?.whatsappBusinessEnabled ? ' (marked as configured in Settings)' : ', which is not configured'}.</p>
        </div>
      </div>
    </Modal>
  );
}
const esc = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const waFormat = (s: string) => esc(s).replace(/\*([^*\n]+)\*/g, '<b>$1</b>').replace(/(^|\s)_([^_\n]+)_/g, '$1<i>$2</i>').replace(/~([^~\n]+)~/g, '<s>$1</s>');
