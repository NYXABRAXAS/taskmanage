import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, setUnauthorizedHandler } from '../lib/api';
import type { User } from '../lib/types';

export interface ClientSettings { companyName: string; companyShortName: string; hoursPerDay: number; weekendDays: number[]; allowEmployeeManualTime: boolean; whatsappManagementNumber: string; whatsappGroupLink: string; whatsappBusinessEnabled: boolean }
interface AuthState {
  user: User | null; permissions: string[]; settings: ClientSettings | null; loading: boolean;
  login: (u: string, p: string) => Promise<void>; logout: () => Promise<void>; refresh: () => Promise<void>;
  can: (p: string) => boolean; isManager: boolean;
}
const Ctx = createContext<AuthState>(null as any);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [permissions, setPerms] = useState<string[]>([]);
  const [settings, setSettings] = useState<ClientSettings | null>(null);
  const [loading, setLoading] = useState(true);

  const apply = (d: any) => { setUser(d.user); setPerms(d.permissions); setSettings(d.settings); };
  const refresh = useCallback(async () => {
    try { apply(await api.get('/auth/me')); } catch { setUser(null); setPerms([]); }
    finally { setLoading(false); }
  }, []);
  useEffect(() => { setUnauthorizedHandler(() => { setUser(null); setPerms([]); }); refresh(); }, [refresh]);

  const login = async (username: string, password: string) => apply(await api.post('/auth/login', { username, password }));
  const logout = async () => { await api.post('/auth/logout').catch(() => {}); setUser(null); setPerms([]); };
  const can = (p: string) => permissions.includes(p);
  const isManager = user?.role === 'SUPER_ADMIN' || user?.role === 'ADMIN';
  return <Ctx.Provider value={{ user, permissions, settings, loading, login, logout, refresh, can, isManager }}>{children}</Ctx.Provider>;
}
export const useAuth = () => useContext(Ctx);
