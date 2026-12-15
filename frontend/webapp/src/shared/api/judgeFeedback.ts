import { BASE_URL } from './api';

type JudgeRunFeedbackParams = {
  projectId: string;
  versionId: string;
  judgeCollectionId: string;
  judgeRunId: string;
};

export type JudgeTraceFeedback = {
  judgedTraceFeedbackId: string;
  verdictFeedback: boolean;
  reasoningFeedback: boolean;
  reasoningFeedbackText: string;
};

export type SetJudgeTraceFeedbackPayload = Omit<JudgeTraceFeedback, 'judgedTraceFeedbackId'> & {
  judgeTemplateId: string;
  traceId: string;
};

export type JudgeTemplateImprovementDraft = {
  guidelineSummary: string;
  originalTemplateContent: string;
  proposedTemplateContent: string;
};

export type UploadedTraceReview = {
  traceId: string;
  isAcceptable: boolean;
  notes: string;
  reviewedAt: string;
};

function uploadedTraceReviewsUrl(projectId: string, versionId: string, collectionId: string) {
  return new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judge-traces/${collectionId}/reviews`,
    BASE_URL
  );
}

export async function getUploadedTraceReviews(
  projectId: string,
  versionId: string,
  collectionId: string,
  signal?: AbortSignal
): Promise<UploadedTraceReview[]> {
  const response = await fetch(uploadedTraceReviewsUrl(projectId, versionId, collectionId), {
    method: 'GET',
    signal,
  });
  if (!response.ok) {
    throw new Error(`Could not load uploaded trace reviews (${response.status})`);
  }
  const data: { reviews: UploadedTraceReview[] } = await response.json();
  if (!Array.isArray(data.reviews)) {
    throw new Error('The uploaded trace reviews response was invalid.');
  }
  return data.reviews;
}

export async function saveUploadedTraceReview(
  projectId: string,
  versionId: string,
  collectionId: string,
  traceId: string,
  review: Pick<UploadedTraceReview, 'isAcceptable' | 'notes'>
): Promise<UploadedTraceReview> {
  const url = uploadedTraceReviewsUrl(projectId, versionId, collectionId);
  url.pathname += `/${traceId}`;
  const response = await fetch(url, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(review),
  });
  if (!response.ok) {
    throw new Error(`Could not save uploaded trace review (${response.status})`);
  }
  return response.json();
}

function isJudgeTraceFeedback(value: unknown): value is JudgeTraceFeedback {
  if (!value || typeof value !== 'object') return false;
  const feedback = value as Record<string, unknown>;
  return (
    typeof feedback.judgedTraceFeedbackId === 'string' &&
    typeof feedback.verdictFeedback === 'boolean' &&
    typeof feedback.reasoningFeedback === 'boolean' &&
    typeof feedback.reasoningFeedbackText === 'string'
  );
}

export async function getEvaluatedTraceIds(
  { projectId, versionId, judgeCollectionId, judgeRunId }: JudgeRunFeedbackParams,
  signal?: AbortSignal
): Promise<string[]> {
  const url = new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}/feedback`,
    BASE_URL
  );
  const response = await fetch(url, { method: 'GET', signal });

  if (response.status === 404) return [];
  if (!response.ok) {
    throw new Error(`Could not load evaluation status (${response.status})`);
  }

  const data: { judgedTraceFeedbacks: { traceId: string }[] } = await response.json();
  if (!Array.isArray(data.judgedTraceFeedbacks)) {
    throw new Error('The evaluation status response was invalid.');
  }
  return data.judgedTraceFeedbacks.map((feedback) => feedback.traceId);
}

export async function getJudgeTraceFeedback(
  { projectId, versionId, judgeCollectionId, judgeRunId }: JudgeRunFeedbackParams,
  traceId: string,
  signal?: AbortSignal
): Promise<JudgeTraceFeedback | null> {
  const url = new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}/trace/${traceId}/feedback`,
    BASE_URL
  );
  const response = await fetch(url, { method: 'GET', signal });

  if (response.status === 404) return null;
  if (!response.ok) {
    throw new Error(`Could not load saved feedback (${response.status})`);
  }

  const data: unknown = await response.json();
  if (!isJudgeTraceFeedback(data)) {
    throw new Error('The saved feedback response was invalid.');
  }
  return data;
}

export async function setJudgeTraceFeedback(
  { projectId, versionId, judgeCollectionId, judgeRunId }: JudgeRunFeedbackParams,
  payload: SetJudgeTraceFeedbackPayload
): Promise<string> {
  const url = new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}/feedback`,
    BASE_URL
  );
  const response = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });

  if (!response.ok) {
    throw new Error(`Feedback submission failed (${response.status})`);
  }

  const data: unknown = await response.json();
  if (
    !data ||
    typeof data !== 'object' ||
    typeof (data as Record<string, unknown>).judgedTraceFeedbackId !== 'string'
  ) {
    throw new Error('The feedback submission response was invalid.');
  }
  return (data as { judgedTraceFeedbackId: string }).judgedTraceFeedbackId;
}

export async function editJudgeTraceFeedback(
  { projectId, versionId, judgeCollectionId, judgeRunId }: JudgeRunFeedbackParams,
  traceId: string,
  feedbackId: string,
  feedback: Omit<JudgeTraceFeedback, 'judgedTraceFeedbackId'>
): Promise<void> {
  const url = new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}/trace/${traceId}/feedback/${feedbackId}`,
    BASE_URL
  );
  const response = await fetch(url, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(feedback),
  });

  if (!response.ok) {
    throw new Error(`Feedback update failed (${response.status})`);
  }
}

export async function improveJudgeTemplateFromFeedback(
  { projectId, versionId, judgeCollectionId, judgeRunId }: JudgeRunFeedbackParams,
  judgeTemplateId: string,
  signal?: AbortSignal
): Promise<JudgeTemplateImprovementDraft> {
  const url = new URL(
    `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}/improve-template`,
    BASE_URL
  );
  const response = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ judgeTemplateId }),
    signal,
  });

  if (!response.ok) {
    throw new Error(`Could not generate template improvements (${response.status})`);
  }

  const data: unknown = await response.json();
  if (!data || typeof data !== 'object') {
    throw new Error('The template improvement response was invalid.');
  }
  const draft = data as Record<string, unknown>;
  if (
    typeof draft.guidelineSummary !== 'string' ||
    typeof draft.originalTemplateContent !== 'string' ||
    typeof draft.proposedTemplateContent !== 'string'
  ) {
    throw new Error('The template improvement response was invalid.');
  }
  return {
    guidelineSummary: draft.guidelineSummary,
    originalTemplateContent: draft.originalTemplateContent,
    proposedTemplateContent: draft.proposedTemplateContent,
  };
}
