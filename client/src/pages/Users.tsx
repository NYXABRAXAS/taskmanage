import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import toast from 'react-hot-toast';
import { UserCog, Plus, Search, KeyRound, Power, Pencil, Archive, BarChart3, MoreHorizontal } from 'lucide-react';
import { api } from '../lib/api';
import { useAuth } from '../context/AuthContext';
import { Card, PageHeader, Loading, Empty, Avatar, Badge, Modal, Field, useLookups, useDirectory, Dropdown, MenuItem, confirmDialog, cx } from '../components/ui';
import { fmtDate, ROLE_LABEL, timeAgo } from '../lib/format';
import type { User } from '../lib/types';

const PERM_LABEL: Record<string, string> = { TASK_CREATE: 'Create & assign tasks', REPORTS_ALL: 'View all reports', TEAM_VIEW: 'View team workload', MANUAL_TIME: 'Manual time entry', AUDIT_VIEW: 'View audit logs', TIME_APPROVE: 'Approve time entries' };

export default function Users() {
  const qc = useQueryClient();
  const { user: me } = useAuth();
  const { data: lk } = useLookups();
  const [f, setF] = useState({ q: '', departmentId: '', role: '', status: '' });
  const [edit, setEdit] = useState<Partial<User> | null>(null);
  const [reset, setReset] = useState<User | null>(null);
  const { data, isLoading } = useQuery<User[]>({ queryKey: ['users', f], queryFn: () => api.get('/users', f) });
  const inv = () => { qc.invalidateQueries({ queryKey: ['users'] }); qc.invalidateQueries({ queryKey: ['directory'] }); };
  const toggle = useMutation({ mutationFn: (u: User) => api.put(`/users/${u.id}`, { status: u.status === 'ACTIVE' ? 'INACTIVE' : 'ACTIVE' }), onSuccess: () => { toast.success('Status updated'); inv(); }, onError: (e: any) => toast.error(e.message) });
  const del = useMutation({ mutationFn: (u: User) => api.del(`/users/${u.id}`), onSuccess: (r: any) => { toast.success(r.message || 'User deleted'); inv(); }, onError: (e: any) => toast.error(e.message) });
  const counts = { total: data?.length || 0, active: data?.filter((u) => u.status === 'ACTIVE').length || 0 };
  return (
    <div>
      <PageHeader icon={<UserCog className="h-5 w-5" />} title="User Management" subtitle={`${counts.active} active of ${counts.total} users · users with task history are archived, never deleted`}
        actions={<button className="btn-primary" onClick={() => setEdit({ role: 'EMPLOYEE', status: 'ACTIVE', permissions: [], aliases: [], availability: 'AVAILABLE' })}><Plus className="h-4 w-4" />Add user</button>} />
      <Card bodyClass="p-0">
        <div className="grid gap-2 border-b border-slate-100 p-3 sm:grid-cols-2 lg:grid-cols-4">
          <div className="relative"><Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" /><input className="input pl-9" placeholder="Search name, email, ID, username…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} /></div>
          <select className="input" value={f.departmentId} onChange={(e) => setF({ ...f, departmentId: e.target.value })}><option value="">All departments</option>{lk?.departments.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select>
          <select className="input" value={f.role} onChange={(e) => setF({ ...f, role: e.target.value })}><option value="">All roles</option>{Object.entries(ROLE_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
          <select className="input" value={f.status} onChange={(e) => setF({ ...f, status: e.target.value })}><option value="">Any status</option><option value="ACTIVE">Active</option><option value="INACTIVE">Inactive</option><option value="ARCHIVED">Archived</option></select>
        </div>
        {isLoading ? <Loading /> : !data?.length ? <Empty title="No users found" /> : (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-100">
              <thead className="bg-slate-50/80"><tr>{['Employee', 'Emp. ID', 'Department / Designation', 'Reporting Manager', 'Role', 'Status', 'Open Tasks', 'Last Login', ''].map((h) => <th key={h} className="th">{h}</th>)}</tr></thead>
              <tbody className="divide-y divide-slate-100 bg-white">
                {data.map((u) => (
                  <tr key={u.id} className={cx('hover:bg-slate-50/60', u.status !== 'ACTIVE' && 'opacity-60')}>
                    <td className="td"><div className="flex items-center gap-3"><Avatar name={u.name} /><div><Link to={`/users/${u.id}`} className="font-medium text-slate-800 hover:text-brand-700">{u.name}</Link><p className="text-xs text-slate-500">{u.email} · @{u.username}</p></div></div></td>
                    <td className="td font-mono text-xs">{u.employeeId}</td>
                    <td className="td text-sm">{u.department?.name || '—'}<p className="text-xs text-slate-500">{u.designation}</p></td>
                    <td className="td text-sm">{u.manager?.name || '—'}</td>
                    <td className="td"><Badge tone={u.role === 'SUPER_ADMIN' ? 'violet' : u.role === 'ADMIN' ? 'brand' : 'slate'}>{ROLE_LABEL[u.role]}</Badge>{u.permissions.length > 0 && <p className="mt-0.5 text-[10px] text-slate-400">+{u.permissions.length} permission(s)</p>}</td>
                    <td className="td"><Badge tone={u.status === 'ACTIVE' ? 'green' : u.status === 'INACTIVE' ? 'amber' : 'slate'}>{u.status.toLowerCase()}</Badge>{u.availability === 'ON_LEAVE' && <Badge tone="amber" className="ml-1">on leave</Badge>}</td>
                    <td className="td text-center tabular-nums">{u.taskCount}</td>
                    <td className="td whitespace-nowrap text-xs text-slate-500">{u.lastLoginAt ? timeAgo(u.lastLoginAt) : 'never'}</td>
                    <td className="td text-right">
                      <Dropdown label={<button className="btn-ghost btn-sm"><MoreHorizontal className="h-4 w-4" /></button>}>
                        <MenuItem icon={<Pencil className="h-4 w-4" />} onClick={() => setEdit(u)}>Edit details</MenuItem>
                        <MenuItem icon={<BarChart3 className="h-4 w-4" />} onClick={() => (window.location.href = `/users/${u.id}`)}>Task history & productivity</MenuItem>
                        <MenuItem icon={<KeyRound className="h-4 w-4" />} onClick={() => setReset(u)}>Reset password</MenuItem>
                        {u.id !== me?.id && <MenuItem icon={<Power className="h-4 w-4" />} onClick={() => toggle.mutate(u)}>{u.status === 'ACTIVE' ? 'Deactivate' : 'Activate'}</MenuItem>}
                        {u.id !== me?.id && <MenuItem danger icon={<Archive className="h-4 w-4" />} onClick={async () => {
                          const r = await confirmDialog({ title: `Remove ${u.name}?`, message: 'If this user has any task history they will be archived (kept for reports). Users with no history are deleted permanently.', danger: true, confirmText: 'Remove' });
                          if (r.ok) del.mutate(u);
                        }}>Delete / archive</MenuItem>}
                      </Dropdown>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
      <UserForm user={edit} onClose={() => setEdit(null)} onSaved={inv} />
      <ResetPassword user={reset} onClose={() => setReset(null)} />
    </div>
  );
}

function UserForm({ user, onClose, onSaved }: { user: Partial<User> | null; onClose: () => void; onSaved: () => void }) {
  const { data: lk } = useLookups();
  const { data: people } = useDirectory();
  const { user: me } = useAuth();
  const [f, setF] = useState<any>({});
  useEffect(() => { if (user) setF({ ...user, departmentId: user.departmentId || '', managerId: user.managerId || '', dateOfJoining: user.dateOfJoining?.slice(0, 10) || '', password: '', aliasesText: (user.aliases || []).join(', ') }); }, [user]);
  const isNew = !user?.id;
  const set = (k: string, v: any) => setF((s: any) => ({ ...s, [k]: v }));
  const save = useMutation({
    mutationFn: () => {
      const body: any = {
        employeeId: f.employeeId, name: f.name, email: f.email, mobile: f.mobile || null, departmentId: f.departmentId || null, designation: f.designation || null,
        managerId: f.managerId || null, role: f.role, dateOfJoining: f.dateOfJoining || null, username: f.username, status: f.status, permissions: f.permissions || [],
        availability: f.availability, aliases: String(f.aliasesText || '').split(',').map((s) => s.trim()).filter(Boolean),
      };
      if (isNew) body.password = f.password;
      return isNew ? api.post('/users', body) : api.put(`/users/${user!.id}`, body);
    },
    onSuccess: () => { toast.success(isNew ? 'User created — they must change the password at first login' : 'User updated'); onSaved(); onClose(); },
    onError: (e: any) => toast.error(e.message),
  });
  if (!user) return null;
  const perms: string[] = f.permissions || [];
  return (
    <Modal open={!!user} onClose={onClose} size="lg" title={isNew ? 'Add user' : `Edit ${user.name}`}
      footer={<><button className="btn-secondary" onClick={onClose}>Cancel</button><button className="btn-primary" disabled={save.isPending} onClick={() => save.mutate()}>{isNew ? 'Create user' : 'Save'}</button></>}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Employee ID" required><input className="input" value={f.employeeId || ''} onChange={(e) => set('employeeId', e.target.value)} placeholder="PH-0110" /></Field>
        <Field label="Employee name" required><input className="input" value={f.name || ''} onChange={(e) => set('name', e.target.value)} /></Field>
        <Field label="Official email ID" required><input type="email" className="input" value={f.email || ''} onChange={(e) => set('email', e.target.value)} /></Field>
        <Field label="Mobile number"><input className="input" value={f.mobile || ''} onChange={(e) => set('mobile', e.target.value)} placeholder="+91 98xxxxxxxx" /></Field>
        <Field label="Department"><select className="input" value={f.departmentId} onChange={(e) => set('departmentId', e.target.value)}><option value="">—</option>{lk?.departments.map((d) => <option key={d.id} value={d.id}>{d.name}</option>)}</select></Field>
        <Field label="Designation"><input className="input" value={f.designation || ''} onChange={(e) => set('designation', e.target.value)} /></Field>
        <Field label="Reporting manager"><select className="input" value={f.managerId} onChange={(e) => set('managerId', e.target.value)}><option value="">—</option>{people?.filter((p) => p.id !== user.id).map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></Field>
        <Field label="User role" required><select className="input" value={f.role} onChange={(e) => set('role', e.target.value)} disabled={user.id === me?.id}>{Object.entries(ROLE_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Date of joining"><input type="date" className="input" value={f.dateOfJoining} onChange={(e) => set('dateOfJoining', e.target.value)} /></Field>
        <Field label="Username" required><input className="input" value={f.username || ''} onChange={(e) => set('username', e.target.value.toLowerCase())} /></Field>
        {isNew && <Field label="Temporary password" required hint="Min 8 characters. User must change it at first login."><input type="text" className="input" value={f.password} onChange={(e) => set('password', e.target.value)} autoComplete="new-password" /></Field>}
        <Field label="Account status"><select className="input" value={f.status} onChange={(e) => set('status', e.target.value)} disabled={user.id === me?.id}><option value="ACTIVE">Active</option><option value="INACTIVE">Inactive</option><option value="ARCHIVED">Archived</option></select></Field>
        <Field label="Availability"><select className="input" value={f.availability} onChange={(e) => set('availability', e.target.value)}><option value="AVAILABLE">Available</option><option value="BUSY">Busy</option><option value="ON_LEAVE">On leave</option></select></Field>
        <Field label="Name aliases (for Excel import)" hint="Comma separated spellings, e.g. Fiaz Ur Reheman" className="sm:col-span-2"><input className="input" value={f.aliasesText || ''} onChange={(e) => set('aliasesText', e.target.value)} /></Field>
        {f.role === 'EMPLOYEE' && (
          <div className="sm:col-span-2">
            <span className="label">Additional permissions</span>
            <div className="grid gap-2 sm:grid-cols-3">
              {(lk?.grantablePermissions || []).map((p) => (
                <label key={p} className="flex items-center gap-2 rounded-lg border border-slate-200 px-3 py-2 text-sm"><input type="checkbox" className="accent-brand-600" checked={perms.includes(p)} onChange={() => set('permissions', perms.includes(p) ? perms.filter((x) => x !== p) : [...perms, p])} />{PERM_LABEL[p] || p}</label>
              ))}
            </div>
          </div>
        )}
      </div>
    </Modal>
  );
}

function ResetPassword({ user, onClose }: { user: User | null; onClose: () => void }) {
  const [p, setP] = useState('');
  useEffect(() => setP(''), [user]);
  const m = useMutation({ mutationFn: () => api.post(`/users/${user!.id}/reset-password`, { password: p }), onSuccess: () => { toast.success('Password reset. Existing sessions were signed out.'); onClose(); }, onError: (e: any) => toast.error(e.message) });
  if (!user) return null;
  return (
    <Modal open onClose={onClose} size="sm" title={`Reset password · ${user.name}`} footer={<><button className="btn-secondary" onClick={onClose}>Cancel</button><button className="btn-primary" disabled={p.length < 8 || m.isPending} onClick={() => m.mutate()}>Reset</button></>}>
      <Field label="New temporary password" hint="Min 8 characters. The user will be asked to change it at next login."><input className="input" value={p} onChange={(e) => setP(e.target.value)} autoComplete="new-password" /></Field>
    </Modal>
  );
}
export { fmtDate };
