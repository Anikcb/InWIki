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

export type UserRole = 'Ceo' | 'Cto' | 'Hr' | 'Employee';

export const ROLES: UserRole[] = ['Ceo', 'Cto', 'Hr', 'Employee'];

const ROLE_LABELS: Record<UserRole, string> = { Ceo: 'CEO', Cto: 'CTO', Hr: 'HR', Employee: 'Employee' };

export function roleLabel(role: UserRole): string {
  return ROLE_LABELS[role] ?? role;
}

export interface User {
  id: string;
  name: string;
  email: string;
  role: UserRole;
  /** CEO, CTO and HR: may manage documents and users. */
  isOwner: boolean;
  createdAt: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: User;
}
