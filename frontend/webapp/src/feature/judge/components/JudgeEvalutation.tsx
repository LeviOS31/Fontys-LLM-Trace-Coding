import { lazy, Suspense, useEffect, useMemo, useState } from 'react';
import {
  Badge,
  Box,
  Button,
  Dialog,
  Flex,
  Progress,
  ScrollArea,
  Text,
  TextArea,
} from '@radix-ui/themes';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import {
  editJudgeTraceFeedback,
  getJudgeTraceFeedback,
  setJudgeTraceFeedback,
  type JudgeTraceFeedback,
} from '../../../shared/api/judgeFeedback';
import { getTrace } from '../../../shared/api/traces';
import { getLlmMessages } from '../../opencode/traceGroup/LLM/traceMessages';
import type { JudgeResult } from '../hooks/judgeUtils';
import { Check, Pencil, X } from 'lucide-react';

export type JudgeEvaluationFeedback = JudgeTraceFeedback;

const LlmContent = lazy(() =>
  import('../../opencode/traceGroup/LLM/LlmContent').then((module) => ({
    default: module.LlmContent,
  }))
);

type Props = {
  readonly projectId: string;
  readonly versionId: string;
  readonly judgeCollectionId: string;
  readonly judgeRunId: string;
  readonly judgeTemplateId: string | null;
  readonly evaluatedTraceIds: ReadonlySet<string>;
  readonly onTraceEvaluated: (traceId: string, feedback: JudgeEvaluationFeedback) => void;
  readonly results: JudgeResult[];
  readonly initialTraceId?: string;
  readonly savedFeedback?: JudgeEvaluationFeedback;
  readonly continueAfterSubmit?: boolean;
  readonly onClose: () => void;
};

export default function JudgeEvaluation({
  projectId,
  versionId,
  judgeCollectionId,
  judgeRunId,
  judgeTemplateId,
  evaluatedTraceIds,
  onTraceEvaluated,
  results,
  initialTraceId,
  savedFeedback,
  continueAfterSubmit = true,
  onClose,
}: Props) {
  const [currentIndex, setCurrentIndex] = useState(() => {
    if (initialTraceId) {
      const initialIndex = results.findIndex((result) => result.traceId === initialTraceId);
      if (initialIndex !== -1) return initialIndex;
    }

    const firstUnevaluatedIndex = results.findIndex(
      (result) => !evaluatedTraceIds.has(result.traceId)
    );
    return firstUnevaluatedIndex === -1 ? results.length - 1 : firstUnevaluatedIndex;
  });
  const [reasoningInput, setReasoningInput] = useState(savedFeedback?.reasoningFeedbackText ?? '');
  const [verdictReview, setVerdictReview] = useState<'correct' | 'incorrect' | null>(
    savedFeedback ? (savedFeedback.verdictFeedback ? 'correct' : 'incorrect') : null
  );
  const [reasoningReview, setReasoningReview] = useState<'accepted' | 'rejected' | null>(
    savedFeedback ? (savedFeedback.reasoningFeedback ? 'accepted' : 'rejected') : null
  );
  const [hasEnteredEditMode, setHasEnteredEditMode] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [submissionError, setSubmissionError] = useState<string | null>(null);
  const selectedResult = results[currentIndex];
  const traceId = selectedResult?.traceId ?? '';
  const isEditing = !evaluatedTraceIds.has(traceId) || hasEnteredEditMode;
  const currentSavedFeedback = traceId === initialTraceId ? savedFeedback : undefined;
  const evaluatedCount = results.filter((result) => evaluatedTraceIds.has(result.traceId)).length;
  const progressValue = results.length === 0 ? 0 : (evaluatedCount / results.length) * 100;
  const canSubmitFeedback =
    selectedResult !== undefined &&
    isEditing &&
    !isSubmitting &&
    verdictReview !== null &&
    reasoningReview !== null &&
    reasoningInput.trim().length > 0;

  const contentQuery = useQuery({
    queryKey: ['judgeEvaluationTraceContent', projectId, versionId, traceId],
    queryFn: ({ signal }) => getTrace(projectId, versionId, traceId, signal),
    retry: false,
    enabled: selectedResult !== undefined,
  });

  const queryClient = useQueryClient();
  const feedbackQueryKey = (forTraceId: string) => [
    'judgeTraceFeedback',
    projectId,
    versionId,
    judgeCollectionId,
    judgeRunId,
    forTraceId,
  ];
  const savedFeedbackQuery = useQuery({
    queryKey: feedbackQueryKey(traceId),
    queryFn: ({ signal }) =>
      getJudgeTraceFeedback(
        { projectId, versionId, judgeCollectionId, judgeRunId },
        traceId,
        signal
      ),
    retry: false,
    enabled: selectedResult !== undefined && evaluatedTraceIds.has(traceId),
  });

  useEffect(() => {
    setHasEnteredEditMode(false);
    setReasoningInput('');
    setVerdictReview(null);
    setReasoningReview(null);
    setSubmissionError(null);
  }, [traceId]);

  useEffect(() => {
    const feedback = currentSavedFeedback ?? savedFeedbackQuery.data;
    if (!feedback || isEditing) return;

    setReasoningInput(feedback.reasoningFeedbackText);
    setVerdictReview(feedback.verdictFeedback ? 'correct' : 'incorrect');
    setReasoningReview(feedback.reasoningFeedback ? 'accepted' : 'rejected');
  }, [currentSavedFeedback, isEditing, savedFeedbackQuery.data]);

  const trace = contentQuery.data;
  const llmMessages = useMemo(() => (trace ? getLlmMessages([trace]) : []), [trace]);
  const verdictTone =
    selectedResult?.verdict?.toLowerCase() === 'true'
      ? 'green'
      : selectedResult?.verdict?.toLowerCase() === 'false'
        ? 'red'
        : 'gray';

  const finishCurrentTrace = (feedback: JudgeEvaluationFeedback) => {
    if (!selectedResult) return;

    const nextEvaluatedIds = new Set(evaluatedTraceIds);
    nextEvaluatedIds.add(selectedResult.traceId);
    onTraceEvaluated(selectedResult.traceId, feedback);

    if (!continueAfterSubmit) {
      onClose();
      return;
    }

    for (let offset = 1; offset < results.length; offset += 1) {
      const nextIndex = (currentIndex + offset) % results.length;
      if (!nextEvaluatedIds.has(results[nextIndex].traceId)) {
        setCurrentIndex(nextIndex);
        setHasEnteredEditMode(false);
        setVerdictReview(null);
        setReasoningReview(null);
        setReasoningInput('');
        setSubmissionError(null);
        return;
      }
    }
  };

  const navigateToResult = (nextIndex: number) => {
    setCurrentIndex(nextIndex);
    setHasEnteredEditMode(false);
    setVerdictReview(null);
    setReasoningReview(null);
    setReasoningInput('');
    setSubmissionError(null);
  };

  const submitFeedback = async () => {
    if (!canSubmitFeedback || !selectedResult) return;

    const feedback: Omit<JudgeEvaluationFeedback, 'judgedTraceFeedbackId'> = {
      verdictFeedback: verdictReview === 'correct',
      reasoningFeedback: reasoningReview === 'accepted',
      reasoningFeedbackText: reasoningInput.trim(),
    };
    const templateId = selectedResult.judgeTemplateId ?? judgeTemplateId;

    setIsSubmitting(true);
    setSubmissionError(null);
    try {
      const feedbackParams = { projectId, versionId, judgeCollectionId, judgeRunId };
      const existingFeedback = currentSavedFeedback ?? savedFeedbackQuery.data;
      let savedFeedbackId = existingFeedback?.judgedTraceFeedbackId;

      if (evaluatedTraceIds.has(selectedResult.traceId)) {
        if (!savedFeedbackId) {
          setSubmissionError('Could not edit feedback because its ID is unavailable.');
          return;
        }
        await editJudgeTraceFeedback(
          feedbackParams,
          selectedResult.traceId,
          savedFeedbackId,
          feedback
        );
      } else {
        if (!templateId) {
          setSubmissionError('Could not submit feedback because the judge template is missing.');
          return;
        }
        savedFeedbackId = await setJudgeTraceFeedback(feedbackParams, {
          judgeTemplateId: templateId,
          traceId: selectedResult.traceId,
          ...feedback,
        });
      }
      const saved = { ...feedback, judgedTraceFeedbackId: savedFeedbackId };
      // Feedback is saved outside React Query, so update the cached copy: reopening this trace shows it at once.
      queryClient.setQueryData(feedbackQueryKey(selectedResult.traceId), saved);
      finishCurrentTrace(saved);
    } catch (error) {
      setSubmissionError(
        error instanceof Error ? error.message : 'Could not submit feedback.'
      );
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <Dialog.Content
        maxWidth="960px"
        onKeyDown={(event) => {
          if (
            event.key === 'Enter' &&
            !event.shiftKey &&
            !event.repeat &&
            canSubmitFeedback
          ) {
            event.preventDefault();
            void submitFeedback();
          }
        }}
        style={{
          height: '90vh',
          maxHeight: '90vh',
          display: 'flex',
          flexDirection: 'column',
          overflow: 'hidden',
        }}
      >
        <Flex direction="column" gap="1" mb="3">
          <Flex justify="between" align="center" mb="1">
            <Text size="2" weight="medium">
              Judge output evaluation progress
            </Text>
            <Text size="2" color="gray">
              {evaluatedCount} of {results.length} traces evaluated
            </Text>
          </Flex>
          <Progress
            aria-label="Judge output evaluation progress"
            value={progressValue}
            max={100}
          />
        </Flex>
        <Flex align="start" justify="between" gap="3" mb="3">
          <Box>
            <Dialog.Title>Judge evaluation results</Dialog.Title>
            <Dialog.Description size="2" color="gray">
              {selectedResult
                ? `Trace ${currentIndex + 1} of ${results.length}`
                : results.length > 0
                  ? 'All traces have already been evaluated.'
                  : 'There are no traces to evaluate.'}
            </Dialog.Description>
          </Box>
          <Button
            type="button"
            variant="ghost"
            color="gray"
            aria-label="Close evaluation"
            onClick={onClose}
          >
            <X size={16} />
          </Button>
        </Flex>
        <Flex
          direction={{ initial: 'column', sm: 'row' }}
          gap="4"
          style={{ flex: 1, minHeight: 0, minWidth: 0 }}
        >
          <Box
            style={{
              flex: 1,
              minHeight: 0,
              minWidth: 0,
              overflowY: 'auto',
              overflowX: 'hidden',
            }}
          >
            {!selectedResult ? (
              <Text color="gray">
                {results.length > 0
                  ? 'All traces in this run have already been evaluated.'
                  : 'There are no traces to evaluate.'}
              </Text>
            ) : contentQuery.isPending ? (
              <Text>Loading trace content…</Text>
            ) : contentQuery.isError ? (
              <Text color="red">
                Could not load trace content:{' '}
                {contentQuery.error instanceof Error
                  ? contentQuery.error.message
                  : String(contentQuery.error)}
              </Text>
            ) : trace ? (
              <Suspense fallback={<Text>Loading LLM content…</Text>}>
                <LlmContent
                  llmMessages={llmMessages}
                  selectedTraceId={traceId}
                  selectedSpanId={null}
                  selectedMessageRole={null}
                  selectedSourceFile={null}
                  setSelectedTrace={() => undefined}
                  scrollRequest={0}
                  onScrollChange={() => undefined}
                />
              </Suspense>
            ) : (
              <Text color="gray">No LLM messages are available for this trace.</Text>
            )}
          </Box>
          {selectedResult && (
            <Box
              width={{ initial: '100%', sm: '320px' }}
              data-testid="evaluation-feedback-scroll-panel"
              style={{
                height: '100%',
                flexShrink: 0,
                minHeight: 0,
                minWidth: 0,
              }}
            >
              <ScrollArea
                type="hover"
                scrollbars="vertical"
                style={{ height: '100%', minHeight: 0 }}
              >
                <Box
                  style={{
                    display: 'flex',
                    flexDirection: 'column',
                    width: '100%',
                    paddingRight: 'var(--space-3)',
                  }}
                >
                  <Flex
                    role="group"
                    aria-label="Result navigation"
                    align="center"
                    justify="between"
                    gap="2"
                    mb="3"
                  >
                    <Button
                      type="button"
                      variant="soft"
                      aria-label="Previous result"
                      disabled={currentIndex <= 0 || isSubmitting}
                      onClick={() => navigateToResult(currentIndex - 1)}
                    >
                      Previous
                    </Button>
                    <Text size="1" color="gray" aria-live="polite">
                      {evaluatedTraceIds.has(traceId) ? 'Evaluated' : 'Not evaluated'}
                    </Text>
                    <Button
                      type="button"
                      variant="soft"
                      aria-label="Next result"
                      disabled={currentIndex >= results.length - 1 || isSubmitting}
                      onClick={() => navigateToResult(currentIndex + 1)}
                    >
                      Next
                    </Button>
                  </Flex>
            {!isEditing && (
              <Flex direction="column" gap="2" mb="3">
                {savedFeedbackQuery.isPending && (
                  <Text size="1" color="gray">
                    Loading saved feedback…
                  </Text>
                )}
                {!savedFeedback &&
                  !savedFeedbackQuery.isPending &&
                  !savedFeedbackQuery.isError &&
                  !savedFeedbackQuery.data && (
                  <Text size="1" color="gray">
                    Saved feedback details are not available yet.
                  </Text>
                  )}
                {savedFeedbackQuery.isError && (
                  <Text role="alert" size="1" color="red">
                    {savedFeedbackQuery.error instanceof Error
                      ? savedFeedbackQuery.error.message
                      : String(savedFeedbackQuery.error)}
                  </Text>
                )}
              </Flex>
            )}
              <Box mb="4">
                <Text as="p" size="3" weight="bold" mb="1" align='center'>
                  Verdict review
                </Text>
                <Flex justify='center' style={{marginTop: '5px', marginBottom: '10px'}}>
                  <Badge
                    color={verdictTone}
                    variant="soft"
                    style={{ fontSize: '1.25em', paddingRight: '0.75em', paddingLeft: '0.75em', paddingBottom: '0.5em', paddingTop: '0.5em' }}
                  >
                    {selectedResult.verdict ?? 'No verdict'}
                  </Badge>
                </Flex>
                <Text as="p" size="1" color="gray" mb="3" align='center'>
                  Is the judge’s verdict correct for this trace?
                </Text>
              <Flex align="center" justify="center" gap="3" mb="3">
                <Button
                  type="button"
                  aria-label="Accept verdict"
                  aria-pressed={verdictReview === 'correct'}
                  onClick={() => setVerdictReview('correct')}
                  disabled={!isEditing || isSubmitting}
                  color="green"
                  variant={verdictReview === 'correct' ? 'solid' : 'soft'}
                  style={
                    verdictReview === 'correct' && (!isEditing || isSubmitting)
                      ? { outline: '2px solid var(--green-8)', outlineOffset: '2px' }
                      : undefined
                  }
                >
                  <Check />
                  Correct
                </Button>
                <Button
                  type="button"
                  aria-label="Reject verdict"
                  aria-pressed={verdictReview === 'incorrect'}
                  onClick={() => setVerdictReview('incorrect')}
                  color="red"
                  variant={verdictReview === 'incorrect' ? 'solid' : 'soft'}
                  disabled={!isEditing || isSubmitting}
                  style={
                    verdictReview === 'incorrect' && (!isEditing || isSubmitting)
                      ? { outline: '2px solid var(--red-8)', outlineOffset: '2px' }
                      : undefined
                  }
                >
                  <X />
                  Incorrect
                </Button>
              </Flex>
              </Box>
              <Box
                pt="3"
                style={{ borderTop: '1px solid var(--gray-6)' }}
              >
                <Text as="p" size="3" weight="bold" mb="1" align="center">
                  Reasoning review
                </Text>
                <Text as="p" size="1" color="gray" mb="3" align="center">
                  Review the judge’s explanation and add your reasoning notes.
                </Text>
                <Text as="p" size="2" weight="medium" mb="1">
                  Judge’s reasoning
                </Text>
                <Text
                  as="p"
                  size="2"
                  color={selectedResult.reasoning ? undefined : 'gray'}
                  mb="3"
                  style={{
                    whiteSpace: 'pre-wrap',
                    border: '1px solid var(--gray-6)',
                    borderRadius: 'var(--radius-2)',
                    backgroundColor: 'var(--gray-2)',
                    padding: 'var(--space-2)',
                  }}
                >
                  {selectedResult.reasoning ?? 'No reasoning was provided.'}
                </Text>
                <Text as="p" size="2" weight="medium" mb="2" align="center">
                  Is the reasoning acceptable?
                </Text>
              <Flex
                role="group"
                aria-label="Reasoning review"
                justify="center"
                gap="3"
                style={{
                  paddingTop: "10px",
                }}
              >
                <Button
                  type="button"
                  aria-label="Confirm reasoning"
                  aria-pressed={reasoningReview === 'accepted'}
                  onClick={() => setReasoningReview('accepted')}
                  color="green"
                  variant={reasoningReview === 'accepted' ? 'solid' : 'soft'}
                  disabled={!isEditing || isSubmitting}
                  style={
                    reasoningReview === 'accepted' && (!isEditing || isSubmitting)
                      ? { outline: '2px solid var(--green-8)', outlineOffset: '2px' }
                      : undefined
                  }
                >
                  <Check />
                  Acceptable
                </Button>
                <Button
                  type="button"
                  aria-label="Reject reasoning"
                  aria-pressed={reasoningReview === 'rejected'}
                  onClick={() => setReasoningReview('rejected')}
                  color="red"
                  variant={reasoningReview === 'rejected' ? 'solid' : 'soft'}
                  disabled={!isEditing || isSubmitting}
                  style={
                    reasoningReview === 'rejected' && (!isEditing || isSubmitting)
                      ? { outline: '2px solid var(--red-8)', outlineOffset: '2px' }
                      : undefined
                  }
                >
                  <X />
                  Not acceptable
                </Button>
              </Flex>
                <Flex direction="column" gap="2" mt="3">
                <Text as="label" htmlFor="reasoning-input" size="2" weight="medium">
                  Your reasoning notes
                </Text>
                <TextArea
                  id="reasoning-input"
                  aria-label="Your reasoning notes"
                  placeholder="Explain your assessment..."
                  value={reasoningInput}
                  onChange={(event) => setReasoningInput(event.target.value)}
                  required
                  disabled={!isEditing || isSubmitting}
                  resize="vertical"
                  style={{
                    minHeight: 120,
                    lineHeight: 1.5,
                    borderRadius: 'var(--radius-3)',
                    backgroundColor: 'var(--gray-1)',
                  }}
                />
                {submissionError && (
                  <Text role="alert" size="1" color="red">
                    {submissionError}
                  </Text>
                )}
                {isEditing && (
                  <Flex justify="end">
                    <Button
                      type="button"
                      variant="solid"
                      disabled={!canSubmitFeedback}
                      onClick={() => void submitFeedback()}
                    >
                      Submit feedback
                    </Button>
                  </Flex>
                )}
              </Flex>
              </Box>
              {!isEditing && (
                <Flex justify="end" pt="3">
                  <Button
                    type="button"
                    variant="solid"
                    disabled={savedFeedbackQuery.isPending}
                    onClick={() => {
                      const feedback = currentSavedFeedback ?? savedFeedbackQuery.data;
                      if (feedback) {
                        setReasoningInput(feedback.reasoningFeedbackText);
                        setVerdictReview(feedback.verdictFeedback ? 'correct' : 'incorrect');
                        setReasoningReview(
                          feedback.reasoningFeedback ? 'accepted' : 'rejected'
                        );
                      }
                      setHasEnteredEditMode(true);
                    }}
                  >
                    <Pencil size={14} />
                    Edit feedback
                  </Button>
                </Flex>
              )}
            </Box>
              </ScrollArea>
            </Box>
          )}
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
