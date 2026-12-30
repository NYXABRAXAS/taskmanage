export type Role = 'SUPER_ADMIN' | 'ADMIN' | 'EMPLOYEE';
export type Priority = 'CRITICAL' | 'HIGH' | 'MEDIUM' | 'LOW';
export type StatusCategory = 'OPEN' | 'ACTIVE' | 'WAITING' | 'REVIEW' | 'TESTING' | 'HOSTING' | 'DONE' | 'CLOSED';

export interface User {
  id: number; employeeId: string; name: string; email: string; mobile?: string | null; departmentId?: number | null;
  department?: { id: number; name: string }; designation?: string | null; managerId?: number | null; manager?: { id: number; name: string };
  role: Role; dateOfJoining?: string | null; username: string; status: 'ACTIVE' | 'INACTIVE' | 'ARCHIVED'; permissions: string[]; aliases: string[];
  availability: 'AVAILABLE' | 'BUSY' | 'ON_LEAVE'; mustChangePassword?: boolean; lastLoginAt?: string | null; taskCount?: number;
}
export interface Brief { id: number; name: string; employeeId?: string; designation?: string | null; departmentId?: number | null; role?: Role; availability?: string; status?: string; managerId?: number | null }
export interface Status { id: number; key: string; label: string; category: StatusCategory; color: string; sortOrder: number; isSystem: boolean; active: boolean }
export interface Lookups {
  departments: { id: number; name: string; code?: string; active: boolean }[];
  projects: { id: number; name: string; client?: string; active: boolean }[];
  categories: { id: number; name: string; active: boolean }[];
  statuses: Status[];
  templates: any[];
  grantablePermissions: string[];
  today: string;
}
export interface Task {
  id: number; code: string; legacyTaskId?: string | null; sourceSheet?: string | null; title: string; description?: string | null;
  project?: { id: number; name: string } | null; projectId?: number | null; department?: { id: number; name: string } | null; departmentId?: number | null;
  category?: { id: number; name: string } | null; categoryId?: number | null; assignee?: Brief | null; assigneeId?: number | null; legacyAssigneeName?: string | null;
  members?: Brief[]; createdBy?: { id: number; name: string } | null; startDate?: string | null; plannedEndDate?: string | null; revisedEndDate?: string | null;
  actualCompletionDate?: string | null; priority: Priority; estimatedHours?: number | null; status: string; statusLabel: string; statusColor: string;
  statusCategory: StatusCategory; progress: number; remarks?: string | null; tags: string[]; deadline?: string | null; actualHours?: number | null;
  trackedHours?: number | null; legacyActualHours?: number | null; legacyDelayDays?: number | null; legacyProductivity?: number | null; delayDays: number; isOverdue: boolean; effortVariancePct?: number | null;
  latestRemark?: string | null; lastUpdatedAt?: string | null; isArchived: boolean; deletedAt?: string | null; acceptedAt?: string | null; submittedAt?: string | null;
  tester?: Brief | null; testerId?: number | null; sentToTestingAt?: string | null; testResult?: 'PASSED' | 'FAILED' | null; hostingFromCategory?: StatusCategory | null;
  createdAt: string; updatedAt: string; lastActivityAt?: string;
}
export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
