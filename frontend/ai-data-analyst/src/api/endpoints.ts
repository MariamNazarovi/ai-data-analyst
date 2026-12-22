import { del, get, post, uploadWithProgress } from './client';
import type {
  Analysis,
  Chart,
  ChatResponse,
  ConversationDetail,
  ConversationSummary,
  Correlations,
  Dashboard,
  DataPreview,
  DatasetDetail,
  DatasetProfile,
  DatasetStatus,
  DatasetSummary,
  OutlierReport,
  Paged,
  ProcessingStatus,
  Report,
  SqlResponse,
  SqlSchema,
} from './types';

export interface PreviewParams {
  page: number;
  pageSize: number;
  search?: string;
  sortColumn?: string;
  sortDescending?: boolean;
}

function query(params: Record<string, string | number | boolean | undefined>): string {
  const search = new URLSearchParams();

  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') {
      search.set(key, String(value));
    }
  }

  const text = search.toString();

  return text ? `?${text}` : '';
}

const datasetPath = (id: string) => `/api/datasets/${encodeURIComponent(id)}`;

export const api = {
  dashboard: () => get<Dashboard>('/api/dashboard'),

  listDatasets: (page: number, pageSize: number, search?: string, status?: ProcessingStatus) =>
    get<Paged<DatasetSummary>>(`/api/datasets${query({ page, pageSize, search, status })}`),

  uploadDataset: (file: File, onProgress: (percent: number) => void) =>
    uploadWithProgress<DatasetDetail>('/api/datasets/upload', file, onProgress),

  getDataset: (id: string) => get<DatasetDetail>(datasetPath(id)),

  getStatus: (id: string) => get<DatasetStatus>(`${datasetPath(id)}/status`),

  deleteDataset: (id: string) => del<void>(datasetPath(id)),

  getPreview: (id: string, params: PreviewParams) =>
    get<DataPreview>(`${datasetPath(id)}/preview${query({ ...params })}`),

  getProfile: (id: string) => get<DatasetProfile>(`${datasetPath(id)}/profile`),

  getCorrelations: (id: string) => get<Correlations>(`${datasetPath(id)}/correlations`),

  getOutliers: (id: string) => get<OutlierReport>(`${datasetPath(id)}/outliers`),

  getCharts: (id: string) =>
    get<{ datasetId: string; charts: Chart[] }>(`${datasetPath(id)}/charts`).then((r) => r.charts),

  analyse: (id: string, forceRefresh: boolean) =>
    post<Analysis>(`${datasetPath(id)}/analyze`, { forceRefresh }),

  getAnalysis: (id: string) => get<Analysis>(`${datasetPath(id)}/analysis`),

  ask: (id: string, question: string, conversationId?: string) =>
    post<ChatResponse>(`${datasetPath(id)}/chat`, { question, conversationId }),

  getConversations: (id: string) => get<ConversationSummary[]>(`${datasetPath(id)}/chat/conversations`),

  getConversation: (id: string, conversationId: string) =>
    get<ConversationDetail>(`${datasetPath(id)}/chat/conversations/${encodeURIComponent(conversationId)}`),

  getSuggestions: (id: string) => get<string[]>(`${datasetPath(id)}/chat/suggestions`),

  generateSql: (id: string, question: string) => post<SqlResponse>(`${datasetPath(id)}/sql`, { question }),

  runSql: (id: string, sql: string) => post<SqlResponse>(`${datasetPath(id)}/sql/execute`, { sql }),

  getSqlSchema: (id: string) => get<SqlSchema>(`${datasetPath(id)}/sql/schema`),

  generateReport: (id: string, includeAiInsights: boolean, includeCharts: boolean) =>
    post<Report>(`${datasetPath(id)}/generate-report`, { includeAiInsights, includeCharts }),

  reportDownloadUrl: (id: string) => `${datasetPath(id)}/report`,
};

/** Query keys, kept together so invalidation after a mutation cannot miss a key by a typo. */
export const keys = {
  dashboard: ['dashboard'] as const,
  datasets: (page: number, pageSize: number, search: string, status: string) =>
    ['datasets', page, pageSize, search, status] as const,
  datasetsRoot: ['datasets'] as const,
  dataset: (id: string) => ['dataset', id] as const,
  status: (id: string) => ['dataset', id, 'status'] as const,
  preview: (id: string, params: PreviewParams) => ['dataset', id, 'preview', params] as const,
  profile: (id: string) => ['dataset', id, 'profile'] as const,
  correlations: (id: string) => ['dataset', id, 'correlations'] as const,
  outliers: (id: string) => ['dataset', id, 'outliers'] as const,
  charts: (id: string) => ['dataset', id, 'charts'] as const,
  analysis: (id: string) => ['dataset', id, 'analysis'] as const,
  conversations: (id: string) => ['dataset', id, 'conversations'] as const,
  conversation: (id: string, conversationId: string) => ['dataset', id, 'conversation', conversationId] as const,
  suggestions: (id: string) => ['dataset', id, 'suggestions'] as const,
  sqlSchema: (id: string) => ['dataset', id, 'sql-schema'] as const,
};
