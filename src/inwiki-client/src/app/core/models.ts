export type DocumentStatus = 'Queued' | 'Processing' | 'Ready' | 'Failed';

export interface InWikiDocument {
  id: string;
  fileName: string;
  status: DocumentStatus;
  chunkCount: number;
  sizeBytes: number;
  error: string | null;
  uploadedAt: string;
}

export interface UploadResult {
  uploaded: number;
  errors: string[];
}

export interface AiStatus {
  ready: boolean;
  message: string;
  readyDocuments: number;
}

/** A passage the answer may cite, numbered as in [1]. */
export interface Source {
  number: number;
  documentId: string;
  fileName: string;
  page: number | null;
  chunkIndex: number;
  text: string;
  score: number;
}

/** An earlier message, sent with follow-up questions. */
export interface ChatTurn {
  fromUser: boolean;
  text: string;
}

/** Events streamed by POST /api/chat. */
export type ChatEvent =
  | { type: 'sources'; data: Source[] }
  | { type: 'token'; data: string }
  | { type: 'done'; data: number[] }
  | { type: 'error'; data: string };

/** What someone may do. Separate from their job title: a CEO can be a Member. */
export type UserRole = 'Member' | 'Editor' | 'Admin';

export const ROLES: UserRole[] = ['Member', 'Editor', 'Admin'];

const ROLE_DESCRIPTIONS: Record<UserRole, string> = {
  Member: 'Asks questions',
  Editor: 'Also uploads and manages documents',
  Admin: 'Also manages users and roles',
};

export function roleLabel(role: UserRole): string {
  return role;
}

export function roleDescription(role: UserRole): string {
  return ROLE_DESCRIPTIONS[role] ?? '';
}

export interface User {
  id: string;
  name: string;
  email: string;
  /** Optional, for display only, like "CEO" or "HR Manager". */
  jobTitle: string | null;
  role: UserRole;
  /** Editors and admins. */
  canManageDocuments: boolean;
  /** Admins. */
  canManageUsers: boolean;
  createdAt: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: User;
}
