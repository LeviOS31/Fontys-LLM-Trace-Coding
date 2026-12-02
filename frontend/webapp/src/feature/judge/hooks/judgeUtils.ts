export type { JudgeTemplate } from '../../../shared/types/judgeTemplate';


export type JudgeCollection = {
  judgeCollectionId: string;
  name: string;
  versionId: string;
  createdAt: string;
  runCount: number;
  traceCount: number;
  succesCount: number;
  failCount: number;
};

// verdict and reasoning are null when the trace failed.
export type JudgeResult = {
  judgeTemplateId?: string;
  traceId: string;
  status: string;
  verdict: string | null;
  reasoning: string | null;
  error: string | null;
  judgingTrace: boolean; //true if trace is judged, false if raw LLM output is judged
  // Probability (0-1) the judge gave its verdict token; null/absent when the provider returned no logprobs.
  confidence?: number | null;
  // Share (0-100) of the repeated judgements that agreed; absent when consistency was not checked.
  consistency?: number | null;
  isTie?: boolean;
  repetitions?: JudgeRepetition[] | null;
};

// One of the repeated judgements of the same item (consistency check).
export type JudgeRepetition = {
  status: string;
  verdict: string | null;
  reasoning: string | null;
  confidence?: number | null;
  error: string | null;
};

// Response of the POST that runs the judge.
export type JudgeResponse = { judgeCollectionId: string; results: JudgeResult[][] };

// One row of the paged run list. The counts are computed by the backend.
export type JudgeRunSummary = {
  judgeRunId: string;
  judgeTemplateId: string | null;
  createdAt: string;
  totalCount: number;
  trueCount: number;
  falseCount: number;
  failedCount: number;
  feedback: string | null;
  averageConfidence?: number | null; // null when no result has a confidence
  lowConfidenceCount?: number;
  averageConsistency?: number | null; // null when consistency was not checked
  inconsistentCount?: number;
};

// Below this the judge's verdict counts as low confidence (kept in sync with the backend).
export const LOW_CONFIDENCE = 0.7;
const HIGH_CONFIDENCE = 0.9;

export const hasConfidence = (value: number | null | undefined): value is number =>
  typeof value === 'number';

export const confidenceColor = (value: number) =>
  value >= HIGH_CONFIDENCE ? 'green' : value >= LOW_CONFIDENCE ? 'amber' : 'red';

export const formatConfidence = (value: number) => `${Math.round(value * 100)}%`;

// How many times each item is judged when consistency is checked (kept in sync with the backend).
export const CONSISTENCY_REPETITIONS = 5;

// 100 = every repetition agreed. 60 is the lowest score without failures (3 of 5); a tie scores 50.
export const consistencyColor = (score: number) =>
  score >= 100 ? 'green' : score >= 60 ? 'amber' : 'red';

export const formatConsistency = (score: number) => `${Math.round(score)}%`;

// "4/5": repetitions that agree with the verdict, out of those that produced one.
export function agreementLabel(result: JudgeResult): string | null {
  const done = (result.repetitions ?? []).filter((r) => r.status.toLowerCase() === 'success');
  if (done.length === 0) return null;
  const agreeing = done.filter((r) => r.verdict?.toLowerCase() === result.verdict?.toLowerCase());
  return `${agreeing.length}/${done.length}`;
}

export type JudgeRunListItem = JudgeRunSummary & { name: string | null };

export type JudgeRunTotals = {
  runs: number;
  totalCount: number;
  trueCount: number;
  falseCount: number;
  failedCount: number;
};

export type RunError = { message: string; raw: string };

export const isJudgeResponse = (value: unknown): value is JudgeResponse => {
  if (!value || typeof value !== 'object') return false;
  const obj = value as Partial<JudgeResponse>;
  return typeof obj.judgeCollectionId === 'string' && Array.isArray(obj.results);
};

export const isOk = (r: JudgeResult) => r.status.toLowerCase() === 'success';
export const isTrue = (r: JudgeResult) => isOk(r) && r.verdict?.toLowerCase() === 'true';

export type JudgeStats = {
  total: number;
  trueCount: number;
  falseCount: number;
  failedCount: number;
  trueRate: number | null;
  falseRate: number | null;
};

export function statsFromCounts(c: {
  totalCount: number;
  trueCount: number;
  falseCount: number;
  failedCount: number;
}): JudgeStats {
  const total = c.totalCount;
  return {
    total,
    trueCount: c.trueCount,
    falseCount: c.falseCount,
    failedCount: c.failedCount,
    trueRate: total === 0 ? null : c.trueCount / total,
    falseRate: total === 0 ? null : c.falseCount / total,
  };
}

export const formatPercent = (value: number | null) =>
  value === null ? '–' : `${(value * 100).toFixed(1)}%`;

export function formatDate(iso: string): string {
  return new Date(iso).toLocaleString('en-US', {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}
