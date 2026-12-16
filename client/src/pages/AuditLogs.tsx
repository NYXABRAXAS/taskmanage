import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { ScrollText, Download } from 'lucide-react';
import { api, download } from '../lib/api';
import { Card, PageHeader, Loading, Empty, Badge, Pagination, useDirectory } from '../components/ui';
import { fmtDateTime } from '../lib/format';

export default function AuditLogs() {
  const [f, setF] = useState({ entityType: '', action: '', actorId: '', q: '', from: '', to: '' });
  const [page, setPage] = useState(1);
  const { data: people } = useDirectory(true);
  const { data: facets } = useQuery<any>({ queryKey: ['audit-facets'], queryFn: () => api.get('/audit/facets') });
  const { data, isLoading } = useQuery<any>({ queryKey: ['audit', f, page], queryFn: () => api.get('/audit', { ...f, page, pageSize: 50 }) });
  const set = (k: string, v: string) => { setF({ ...f, [k]: v }); setPage(1); };
  const show = (v: any) => (v === null || v === undefined ? '' : typeof v === 'object' ? JSON.stringify(v) : String(v));
  const link = (l: any) => (['TASK', 'TIME', 'COMMENT', 'ATTACHMENT'].includes(l.entityType) && l.entityId ? `/tasks/${l.entityId}` : l.entityType === 'USER' && l.entityId ? `/users/${l.entityId}` : null);
  return (
    <div>
      <PageHeader icon={<ScrollText className="h-5 w-5" />} title="Audit Logs" subtitle="Complete trail of who changed what, when, and why. Records are never deleted."
        actions={<button className="btn-secondary" onClick={() => toast.promise(download('/audit', { ...f, format: 'csv' }), { loading: 'Exporting…', success: 'Downloaded', error: (e) => e.message })}><Download className="h-4 w-4" />Export CSV</button>} />
      <Card bodyClass="p-0">
        <div className="grid gap-2 border-b border-slate-100 p-3 sm:grid-cols-3 xl:grid-cols-6">
          <input className="input" placeholder="Search reference / reason…" value={f.q} onChange={(e) => set('q', e.target.value)} />
          <select className="input" value={f.entityType} onChange={(e) => set('entityType', e.target.value)}><option value="">All entities</option>{facets?.entityTypes.map((x: string) => <option key={x}>{x}</option>)}</select>
          <select className="input" value={f.action} onChange={(e) => set('action', e.target.value)}><option value="">All actions</option>{facets?.actions.map((x: string) => <option key={x}>{x}</option>)}</select>
          <select className="input" value={f.actorId} onChange={(e) => set('actorId', e.target.value)}><option value="">All users</option>{people?.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select>
          <input type="date" className="input" value={f.from} onChange={(e) => set('from', e.target.value)} />
          <input type="date" className="input" value={f.to} onChange={(e) => set('to', e.target.value)} />
        </div>
        {isLoading ? <Loading /> : !data?.items.length ? <Empty title="No audit records" /> : (
          <div className="overflow-x-auto">
            <table className="min-w-full text-sm">
              <thead className="bg-slate-50/80"><tr>{['Timestamp', 'User', 'Entity', 'Reference', 'Action', 'Field', 'Previous value', 'New value', 'Reason / comment', 'IP'].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
              <tbody className="divide-y divide-slate-100">
                {data.items.map((l: any) => (
                  <tr key={l.id} className="align-top">
                    <td className="td whitespace-nowrap text-xs text-slate-500">{fmtDateTime(l.createdAt)}</td>
                    <td className="td whitespace-nowrap">{l.actor?.name || <span className="text-slate-400">System</span>}</td>
                    <td className="td"><Badge>{l.entityType}</Badge></td>
                    <td className="td whitespace-nowrap font-mono text-xs">{link(l) ? <Link to={link(l)!} className="text-brand-600 hover:underline">{l.entityRef || l.entityId}</Link> : l.entityRef}</td>
                    <td className="td whitespace-nowrap text-xs font-medium">{l.action}</td>
                    <td className="td text-xs text-slate-500">{l.field}</td>
                    <td className="td max-w-[200px] break-words text-xs text-rose-600">{show(l.oldValue)}</td>
                    <td className="td max-w-[260px] break-words text-xs text-emerald-700">{show(l.newValue)}</td>
                    <td className="td max-w-[240px] text-xs text-slate-600">{l.reason}</td>
                    <td className="td text-xs text-slate-400">{l.ip}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <Pagination page={page} pageSize={50} total={data?.total || 0} onPage={setPage} />
      </Card>
    </div>
  );
}
