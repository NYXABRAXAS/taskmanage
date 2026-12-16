import { lazy, Suspense, type ReactNode } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { useAuth } from './context/AuthContext';
import Layout from './components/Layout';
import Login from './pages/Login';
import { Loading } from './components/ui';

const Dashboard = lazy(() => import('./pages/Dashboard'));
const MyTasks = lazy(() => import('./pages/MyTasks'));
const AllTasks = lazy(() => import('./pages/AllTasks'));
const TaskCreate = lazy(() => import('./pages/TaskCreate'));
const TaskDetail = lazy(() => import('./pages/TaskDetail'));
const DailyUpdates = lazy(() => import('./pages/DailyUpdates'));
const Team = lazy(() => import('./pages/Team'));
const Users = lazy(() => import('./pages/Users'));
const UserProfile = lazy(() => import('./pages/UserProfile'));
const Kanban = lazy(() => import('./pages/Kanban'));
const Calendar = lazy(() => import('./pages/Calendar'));
const DailyReports = lazy(() => import('./pages/DailyReports'));
const MonthlyReports = lazy(() => import('./pages/MonthlyReports'));
const Analytics = lazy(() => import('./pages/Analytics'));
const Notifications = lazy(() => import('./pages/Notifications'));
const AuditLogs = lazy(() => import('./pages/AuditLogs'));
const SettingsPage = lazy(() => import('./pages/Settings'));

function Guard({ perm, children }: { perm?: string; children: ReactNode }) {
  const { can } = useAuth();
  if (perm && !can(perm)) return <div className="card p-10 text-center text-sm text-slate-500">You do not have permission to view this page.</div>;
  return <>{children}</>;
}

export default function App() {
  const { user, loading } = useAuth();
  if (loading) return <Loading label="Starting portal…" />;
  if (!user) return <Routes><Route path="*" element={<Login />} /></Routes>;
  return (
    <Suspense fallback={<Loading />}>
      <Routes>
        <Route element={<Layout />}>
          <Route index element={<Dashboard />} />
          <Route path="my-tasks" element={<MyTasks />} />
          <Route path="tasks" element={<AllTasks />} />
          <Route path="tasks/new" element={<Guard perm="TASK_CREATE"><TaskCreate /></Guard>} />
          <Route path="tasks/:id/edit" element={<Guard perm="TASK_EDIT_ANY"><TaskCreate /></Guard>} />
          <Route path="tasks/:id" element={<TaskDetail />} />
          <Route path="updates" element={<DailyUpdates />} />
          <Route path="time" element={<DailyUpdates initialTab="time" />} />
          <Route path="team" element={<Guard perm="TEAM_VIEW"><Team /></Guard>} />
          <Route path="users" element={<Guard perm="USERS_MANAGE"><Users /></Guard>} />
          <Route path="users/:id" element={<UserProfile />} />
          <Route path="kanban" element={<Kanban />} />
          <Route path="calendar" element={<Calendar />} />
          <Route path="reports/daily" element={<Guard perm="REPORTS_ALL"><DailyReports /></Guard>} />
          <Route path="reports/monthly" element={<Guard perm="REPORTS_ALL"><MonthlyReports /></Guard>} />
          <Route path="analytics" element={<Analytics />} />
          <Route path="notifications" element={<Notifications />} />
          <Route path="audit" element={<Guard perm="AUDIT_VIEW"><AuditLogs /></Guard>} />
          <Route path="settings" element={<Guard perm="SETTINGS_MANAGE"><SettingsPage /></Guard>} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Route>
      </Routes>
    </Suspense>
  );
}
