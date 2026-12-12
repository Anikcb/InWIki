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
