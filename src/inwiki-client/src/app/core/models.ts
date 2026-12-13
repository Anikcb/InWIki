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

/** A chat in the list. */
export interface ConversationSummary {
  id: string;
  title: string;
  updatedAt: string;
}

/** A saved question or answer. */
export interface StoredMessage {
  id: number;
  fromUser: boolean;
  text: string;
  sources: Source[];
  cited: number[];
  error: string | null;
  createdAt: string;
}

export interface Conversation {
  id: string;
  title: string;
  updatedAt: string;
  messages: StoredMessage[];
}

/** Events streamed by POST /api/chat. */
export type ChatEvent =
  | { type: 'conversation'; data: { id: string; title: string } }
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
  /** False while an invited user hasn't chosen a password yet. */
  passwordSet: boolean;
  createdAt: string;
}

export interface SetupStatus {
  setupRequired: boolean;
  /** Whether a mail server is set up for invitations and "forgot password". */
  emailEnabled: boolean;
}

/** The result of inviting someone. Without email, `link` is the invitation link to pass on. */
export interface Invitation {
  user: User;
  emailSent: boolean;
  link: string | null;
  emailError: string | null;
}

/** Who an invitation or password reset link is for. */
export interface PasswordLink {
  purpose: 'invitation' | 'reset';
  name: string;
  email: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: User;
}
