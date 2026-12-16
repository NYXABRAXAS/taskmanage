import { useState } from 'react';
import { useAuth } from '../context/AuthContext';
import { Spinner } from '../components/ui';
import { CheckCircle2, Lock, User } from 'lucide-react';

export default function Login() {
  const { login } = useAuth();
  const [u, setU] = useState(''); const [p, setP] = useState('');
  const [err, setErr] = useState(''); const [busy, setBusy] = useState(false);
  const submit = async (e: React.FormEvent) => {
    e.preventDefault(); setErr(''); setBusy(true);
    try { await login(u.trim(), p); } catch (x: any) { setErr(x.message); } finally { setBusy(false); }
  };
  return (
    <div className="grid min-h-full lg:grid-cols-2">
      <div className="relative hidden overflow-hidden bg-slate-900 lg:block">
        <div className="absolute -left-24 -top-24 h-96 w-96 rounded-full bg-brand-600/30 blur-3xl" />
        <div className="absolute bottom-0 right-0 h-96 w-96 rounded-full bg-violet-600/20 blur-3xl" />
        <div className="relative flex h-full flex-col justify-between p-12 text-white">
          <div className="flex items-center gap-3">
            <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-gradient-to-br from-brand-500 to-violet-600 text-lg font-bold">P</div>
            <div><p className="font-semibold">ProHorizon Digitech</p><p className="text-xs text-slate-400">Internal Task & Productivity Portal</p></div>
          </div>
          <div>
            <h2 className="max-w-md text-3xl font-semibold leading-tight">Plan, track and report the team's work — all in one place.</h2>
            <ul className="mt-6 space-y-3 text-sm text-slate-300">
              {['Daily work updates with full history', 'Time tracking, delays & productivity metrics', 'One-click WhatsApp, PDF & Excel daily reports', 'Approval workflow with complete audit trail'].map((t) => (
                <li key={t} className="flex items-center gap-2"><CheckCircle2 className="h-4 w-4 text-brand-300" />{t}</li>
              ))}
            </ul>
          </div>
          <p className="text-xs text-slate-500">© {new Date().getFullYear()} ProHorizon Digitech Pvt Ltd · Internal use only</p>
        </div>
      </div>
      <div className="flex items-center justify-center p-6">
        <form onSubmit={submit} className="w-full max-w-sm">
          <div className="mb-8 lg:hidden"><div className="flex h-11 w-11 items-center justify-center rounded-xl bg-brand-600 text-lg font-bold text-white">P</div></div>
          <h1 className="text-2xl font-semibold text-slate-900">Welcome back</h1>
          <p className="mt-1 text-sm text-slate-500">Sign in with your username or official email.</p>
          <div className="mt-8 space-y-4">
            <label className="block"><span className="label">Username or email</span>
              <div className="relative"><User className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" /><input autoFocus className="input pl-9" value={u} onChange={(e) => setU(e.target.value)} autoComplete="username" required /></div>
            </label>
            <label className="block"><span className="label">Password</span>
              <div className="relative"><Lock className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" /><input type="password" className="input pl-9" value={p} onChange={(e) => setP(e.target.value)} autoComplete="current-password" required /></div>
            </label>
            {err && <p className="rounded-lg bg-rose-50 px-3 py-2 text-sm text-rose-700">{err}</p>}
            <button className="btn-primary w-full py-2.5" disabled={busy}>{busy ? <Spinner className="h-4 w-4 text-white" /> : 'Sign in'}</button>
          </div>
          <p className="mt-6 text-center text-xs text-slate-400">Forgot your password? Ask your administrator to reset it.</p>
        </form>
      </div>
    </div>
  );
}
