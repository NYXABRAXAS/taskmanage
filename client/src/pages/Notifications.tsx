import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Bell, CheckCheck } from 'lucide-react';
import { api } from '../lib/api';
import { Card, PageHeader, Loading, Empty, Badge, Tabs, cx } from '../components/ui';
import { fmtDateTime } from '../lib/format';

const TONE: Record<string, any> = { OVERDUE: 'red', BLOCKER: 'amber', TASK_REJECTED: 'amber', TASK_APPROVED: 'green', TASK_ASSIGNED: 'brand', TASK_REASSIGNED: 'violet', DEADLINE_CHANGED: 'amber', DUE_SOON: 'amber', TASK_SUBMITTED: 'blue', PROGRESS_UPDATE: 'slate' };
export default function Notifications() {
  const qc = useQueryClient(); const nav = useNavigate();
  const [tab, setTab] = useState<'all' | 'unread'>('all');
  const { data, isLoading } = useQuery<any>({ queryKey: ['notifications', tab], queryFn: () => api.get('/notifications', { limit: 200, unread: tab === 'unread' ? 1 : undefined }) });
  const inv = () => { qc.invalidateQueries({ queryKey: ['notifications'] }); qc.invalidateQueries({ queryKey: ['notif-count'] }); };
  const open = async (n: any) => { if (!n.readAt) { await api.post(`/notifications/${n.id}/read`); inv(); } if (n.link) nav(n.link); };
  return (
    <div>
      <PageHeader icon={<Bell className="h-5 w-5" />} title="Notifications" subtitle={`${data?.unread ?? 0} unread`} actions={<button className="btn-secondary" onClick={async () => { await api.post('/notifications/read-all'); inv(); }}><CheckCheck className="h-4 w-4" />Mark all read</button>} />
      <Tabs value={tab} onChange={setTab} className="mb-3" tabs={[{ value: 'all', label: 'All' }, { value: 'unread', label: 'Unread', count: data?.unread }]} />
      <Card bodyClass="p-0">
        {isLoading ? <Loading /> : !data?.items.length ? <Empty title="No notifications" /> : (
          <ul className="divide-y divide-slate-100">{data.items.map((n: any) => (
            <li key={n.id}><button onClick={() => open(n)} className={cx('flex w-full items-start gap-3 px-4 py-3 text-left hover:bg-slate-50', !n.readAt && 'bg-brand-50/40')}>
              <span className={cx('mt-2 h-2 w-2 shrink-0 rounded-full', n.readAt ? 'bg-slate-200' : 'bg-brand-500')} />
              <span className="flex-1"><span className="flex flex-wrap items-center gap-2"><b className="text-sm font-medium text-slate-800">{n.title}</b><Badge tone={TONE[n.type] || 'slate'}>{n.type.replace(/_/g, ' ').toLowerCase()}</Badge></span>{n.body && <span className="mt-0.5 block text-sm text-slate-600">{n.body}</span>}</span>
              <span className="whitespace-nowrap text-xs text-slate-400">{fmtDateTime(n.createdAt)}</span>
            </button></li>
          ))}</ul>
        )}
      </Card>
    </div>
  );
}
