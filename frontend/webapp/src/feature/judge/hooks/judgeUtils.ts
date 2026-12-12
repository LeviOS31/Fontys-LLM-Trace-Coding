export type { JudgeTemplate } from '../../../shared/types/judgeTemplate';
import type { OutputSafetyReview } from '../../../shared/types/outputSafety';

export type JudgeCollection = {
  judgeCollectionId: string;
  judgeTemplateId?: string | null;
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
  // Share (0-1) of the runs that gave the majority answer; absent on results judged before it was measured.
  consistency?: number | null;
  // How firmly (0-1) the runs that agree with the verdict support it, read before their reasoning states the
  // conclusion. Complements consistency. A relative score, not a calibrated probability. Null when not measured.
  confidence?: number | null;
  confidenceRuns?: number | null; // valid prefill runs behind the confidence
  leakageRate?: number | null;
  confidenceStd?: number | null;
  nRuns?: number | null; // how many times the item was judged
  isTie?: boolean;
  runs?: JudgeRun[] | null;
  safetyReview?: OutputSafetyReview | null;
};

// One of the runs of the judge on the same item.
export type JudgeRun = {
  status: string;
  verdict: string | null;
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
  templateVersionNumber?: number | null;
  feedback: string | null;
  averageConfidence?: number | null; // average confidence (0-1); null when no result has one
  averageConsistency?: number | null; // null for runs judged before consistency was measured
  inconsistentCount?: number;
};

export const hasValue = (value: number | null | undefined): value is number =>
  typeof value === 'number';

// 1 = every run agreed. With 100 runs, below 0.6 the judge is close to a coin flip.
export const consistencyColor = (share: number) =>
  share >= 1 ? 'green' : share >= 0.6 ? 'amber' : 'red';

export const formatConsistency = (share: number) => `${Math.round(share * 100)}%`;

export const formatConfidence = (value: number) => `${Math.round(value * 100)}%`;

// Shown with the confidence until thresholds are set from collected data (no colour bands yet).
export const CONFIDENCE_TOOLTIP =
  'How firmly the judge runs that agree with the verdict support it, read before the reasoning states its conclusion. Complements consistency (how many runs agree). Relative score, not a calibrated probability.';

const isSuccess = (run: JudgeRun) => run.status.toLowerCase() === 'success';

// "97/100": runs that gave the majority answer, out of all runs.
export function agreementLabel(result: JudgeResult): string | null {
  const runs = result.runs ?? [];
  if (runs.length === 0) return null;
  const agreeing = runs.filter(
    (r) => isSuccess(r) && r.verdict?.toLowerCase() === result.verdict?.toLowerCase()
  );
  return `${agreeing.length}/${runs.length}`;
}

// "97 true · 3 false · 0 failed": how the runs answered.
export function runBreakdown(result: JudgeResult): string | null {
  const runs = result.runs ?? [];
  if (runs.length === 0) return null;
  const trueRuns = runs.filter((r) => isSuccess(r) && r.verdict?.toLowerCase() === 'true').length;
  const falseRuns = runs.filter((r) => isSuccess(r) && r.verdict?.toLowerCase() === 'false').length;
  return `${trueRuns} true · ${falseRuns} false · ${runs.length - trueRuns - falseRuns} failed`;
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
