// Mirrors the API DTOs. Enums arrive as strings, so they are typed as string unions here and the
// UI switches on them without a lookup table.

export type ProcessingStatus = 'Pending' | 'Processing' | 'Completed' | 'Failed';
export type ColumnRole = 'Numeric' | 'Categorical' | 'Temporal' | 'Boolean' | 'FreeText' | 'Identifier' | 'Empty';
export type Severity = 'Info' | 'Warning' | 'Critical';
export type Generator = 'LanguageModel' | 'Heuristic';
export type ChartType =
  | 'Histogram'
  | 'Bar'
  | 'HorizontalBar'
  | 'Line'
  | 'Scatter'
  | 'Pie'
  | 'BoxPlot'
  | 'Heatmap';

export interface ApiEnvelope<T> {
  success: boolean;
  message: string;
  errors?: string[];
  validationErrors?: Record<string, string[]>;
  errorCode?: string;
  traceId?: string;
  data?: T;
}

export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPrevious: boolean;
  hasNext: boolean;
}

export interface DatasetSummary {
  id: string;
  fileName: string;
  fileType: string;
  fileSizeBytes: number;
  rowCount: number;
  columnCount: number;
  uploadedAt: string;
  processingStatus: ProcessingStatus;
  errorMessage?: string;
}

export interface ColumnInfo {
  name: string;
  sqlName: string;
  ordinalPosition: number;
  dataType: string;
  role: ColumnRole;
  missingCount: number;
  missingPercentage: number;
  uniqueCount: number;
}

export interface DatasetOverview {
  rowCount: number;
  columnCount: number;
  missingCells: number;
  missingPercentage: number;
  duplicateRows: number;
  duplicateRowPercentage: number;
  numericColumns: number;
  categoricalColumns: number;
  temporalColumns: number;
  textColumns: number;
  qualityScore: number;
  qualityIssueCount: number;
  totalOutliers: number;
}

export interface DatasetDetail extends DatasetSummary {
  processedAt?: string;
  processingDurationMs?: number;
  columns: ColumnInfo[];
  overview?: DatasetOverview;
}

export interface DatasetStatus {
  id: string;
  processingStatus: ProcessingStatus;
  errorMessage?: string;
  rowCount: number;
  columnCount: number;
  isTerminal: boolean;
}

export type CellValue = string | number | boolean | null;

export interface DataPreview {
  columns: string[];
  rows: CellValue[][];
  page: number;
  pageSize: number;
  totalRows: number;
  totalPages: number;
}

export interface NumericStats {
  count: number;
  min: number;
  max: number;
  mean: number;
  median: number;
  standardDeviation: number;
  variance: number;
  q1: number;
  q3: number;
  interquartileRange: number;
  sum: number;
  skewness: number;
}

export interface CategoryFrequency {
  value: string;
  count: number;
  percentage: number;
}

export interface CategoricalStats {
  uniqueCount: number;
  mode?: string;
  modeCount: number;
  normalisedEntropy: number;
  topValues: CategoryFrequency[];
}

export interface TemporalStats {
  min: string;
  max: string;
  distinctDays: number;
  spanDays: number;
  granularity: string;
}

export interface OutlierSummary {
  columnName: string;
  evaluatedCount: number;
  lowerFence: number;
  upperFence: number;
  iqrOutlierCount: number;
  iqrOutlierPercentage: number;
  zScoreThreshold: number;
  zScoreOutlierCount: number;
  zScoreOutlierPercentage: number;
  exampleValues: number[];
}

export interface ColumnProfile {
  name: string;
  ordinalPosition: number;
  dataType: string;
  role: ColumnRole;
  totalCount: number;
  missingCount: number;
  missingPercentage: number;
  uniqueCount: number;
  uniquePercentage: number;
  numeric?: NumericStats;
  categorical?: CategoricalStats;
  temporal?: TemporalStats;
  outliers?: OutlierSummary;
  sampleValues: string[];
}

export interface QualityIssue {
  code: string;
  columnName?: string;
  severity: Severity;
  title: string;
  description: string;
  suggestedFix: string;
  affectedCount: number;
  affectedPercentage: number;
  exampleValues: string[];
}

export interface DatasetProfile {
  datasetId: string;
  fileName: string;
  overview: DatasetOverview;
  columns: ColumnProfile[];
  qualityIssues: QualityIssue[];
  sampleRows: Record<string, string | null>[];
  generatedAt: string;
  truncated: boolean;
}

export interface CorrelationPair {
  columnA: string;
  columnB: string;
  coefficient: number;
  strength: string;
  direction: string;
  sampleSize: number;
}

export interface Correlations {
  datasetId: string;
  columns: string[];
  matrix: number[][];
  strongestPositive: CorrelationPair[];
  strongestNegative: CorrelationPair[];
  caveat: string;
}

export interface OutlierReport {
  datasetId: string;
  totalOutlierCount: number;
  columns: OutlierSummary[];
  methodNote: string;
}

export interface ChartPoint {
  label?: string;
  x?: number;
  y?: number;
  series?: string;
}

export interface BoxPlot {
  label: string;
  minimum: number;
  q1: number;
  median: number;
  q3: number;
  maximum: number;
  count: number;
  outliers: number[];
}

export interface Heatmap {
  xLabels: string[];
  yLabels: string[];
  values: number[][];
  minValue: number;
  maxValue: number;
}

export interface Chart {
  id: string;
  type: ChartType;
  title: string;
  subtitle?: string;
  rationale: string;
  xAxisLabel?: string;
  yAxisLabel?: string;
  sourceColumns: string[];
  points: ChartPoint[];
  boxPlots?: BoxPlot[];
  heatmap?: Heatmap;
  isSampled: boolean;
}

export interface Dashboard {
  totalDatasets: number;
  completedDatasets: number;
  processingDatasets: number;
  failedDatasets: number;
  totalRows: number;
  totalStorageBytes: number;
  totalAnalyses: number;
  totalConversations: number;
  aiEnabled: boolean;
  aiModel?: string;
  recentDatasets: DatasetSummary[];
}

export interface Insight {
  title: string;
  detail: string;
  relatedColumn?: string;
  category: string;
}

export interface Trend {
  title: string;
  detail: string;
  direction: string;
  relatedColumns: string[];
}

export interface Recommendation {
  title: string;
  detail: string;
  priority: 'high' | 'medium' | 'low' | string;
  expectedImpact?: string;
}

export interface Analysis {
  id: string;
  datasetId: string;
  status: string;
  generatedBy: Generator;
  model?: string;
  executiveSummary: string;
  keyInsights: Insight[];
  dataQuality: Insight[];
  trends: Trend[];
  recommendations: Recommendation[];
  createdAt: string;
  durationMs: number;
  fallbackReason?: string;
}

export interface QueryResult {
  columns: string[];
  rows: CellValue[][];
  rowCount: number;
  truncated: boolean;
}

export interface ChatResponse {
  conversationId: string;
  messageId: string;
  answer: string;
  interpretation?: string;
  executedSql?: string;
  result?: QueryResult;
  generatedBy: Generator;
  model?: string;
  durationMs: number;
  fallbackReason?: string;
  createdAt: string;
}

export interface ChatMessage {
  id: string;
  role: 'User' | 'Assistant' | 'System';
  content: string;
  executedSql?: string;
  result?: QueryResult;
  generatedBy?: Generator;
  createdAt: string;
  durationMs: number;
}

export interface ConversationSummary {
  id: string;
  title: string;
  createdAt: string;
  lastMessageAt: string;
  messageCount: number;
}

export interface ConversationDetail {
  id: string;
  datasetId: string;
  title: string;
  createdAt: string;
  messages: ChatMessage[];
}

export interface SqlResponse {
  question: string;
  generatedSql: string;
  executedSql?: string;
  isValid: boolean;
  validationError?: string;
  result?: QueryResult;
  explanation: string;
  durationMs: number;
}

export interface SqlSchema {
  datasetId: string;
  tableName: string;
  rowCount: number;
  columns: { name: string; sqlName: string; sqlType: string; role: string }[];
  safetyRules: string[];
}

export interface Report {
  id: string;
  datasetId: string;
  format: string;
  fileName: string;
  sizeBytes: number;
  generatedAt: string;
  downloadUrl: string;
}
