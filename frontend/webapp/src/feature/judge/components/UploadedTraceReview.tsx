import { lazy, Suspense, useEffect, useMemo, useState } from 'react';
import { Box, Button, Dialog, Flex, Progress, Text, TextArea } from '@radix-ui/themes';
import { useQuery } from '@tanstack/react-query';
import { Check, X } from 'lucide-react';
import {
  getUploadedTraceReviews,
  saveUploadedTraceReview,
  type UploadedTraceReview as Review,
} from '../../../shared/api/judgeFeedback';
import { getTrace, getJudgeTraceCollectionTraces } from '../../../shared/api/traces';
import { getLlmMessages } from '../../opencode/traceGroup/LLM/traceMessages';

const LlmContent = lazy(() =>
  import('../../opencode/traceGroup/LLM/LlmContent').then((module) => ({
    default: module.LlmContent,
  }))
);

type Props = {
  readonly projectId: string;
  readonly versionId: string;
  readonly collectionId: string;
  readonly onClose: () => void;
};

export default function UploadedTraceReview({
  projectId,
  versionId,
  collectionId,
  onClose,
}: Props) {
  const [currentIndex, setCurrentIndex] = useState<number | null>(null);
  const [reviews, setReviews] = useState<Review[]>([]);
  const [isAcceptable, setIsAcceptable] = useState<boolean | null>(null);
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const tracesQuery = useQuery({
    queryKey: ['uploadedJudgeTraces', projectId, versionId, collectionId],
    queryFn: ({ signal }) =>
      getJudgeTraceCollectionTraces(projectId, versionId, collectionId, signal),
    retry: false,
  });
  const reviewsQuery = useQuery({
    queryKey: ['uploadedJudgeTraceReviews', projectId, versionId, collectionId],
    queryFn: ({ signal }) => getUploadedTraceReviews(projectId, versionId, collectionId, signal),
    retry: false,
  });

  useEffect(() => {
    if (!tracesQuery.data || !reviewsQuery.data) return;

    setReviews(reviewsQuery.data);
    const initialReviewedIds = new Set(reviewsQuery.data.map((review) => review.traceId));
    const firstUnjudgedIndex = tracesQuery.data.findIndex(
      (item) => !initialReviewedIds.has(item.traceId)
    );
    setCurrentIndex(firstUnjudgedIndex === -1 ? tracesQuery.data.length - 1 : firstUnjudgedIndex);
  }, [tracesQuery.data, reviewsQuery.data]);

  const trace =
    currentIndex === null || currentIndex < 0 ? undefined : tracesQuery.data?.[currentIndex];
  const savedReview = reviews.find((review) => review.traceId === trace?.traceId);
  useEffect(() => {
    setIsAcceptable(savedReview?.isAcceptable ?? null);
    setNotes(savedReview?.notes ?? '');
    setError(null);
  }, [trace?.traceId, savedReview?.isAcceptable, savedReview?.notes]);

  const traceQuery = useQuery({
    queryKey: ['uploadedJudgeTraceContent', projectId, versionId, trace?.traceId],
    queryFn: ({ signal }) => getTrace(projectId, versionId, trace!.traceId, signal),
    retry: false,
    enabled: Boolean(trace),
  });
  const llmMessages = useMemo(
    () => (traceQuery.data ? getLlmMessages([traceQuery.data]) : []),
    [traceQuery.data]
  );
  const reviewedIds = useMemo(() => new Set(reviews.map((review) => review.traceId)), [reviews]);
  const reviewedCount =
    tracesQuery.data?.filter((item) => reviewedIds.has(item.traceId)).length ?? 0;
  const traceCount = tracesQuery.data?.length ?? 0;
  const progressValue = traceCount === 0 ? 0 : (reviewedCount / traceCount) * 100;
  const canSave =
    trace !== undefined &&
    traceQuery.data !== undefined &&
    isAcceptable !== null &&
    notes.trim().length > 0 &&
    !saving;

  const saveReview = async () => {
    if (!canSave || !trace || currentIndex === null || isAcceptable === null) return;

    setSaving(true);
    setError(null);
    try {
      const saved = await saveUploadedTraceReview(
        projectId,
        versionId,
        collectionId,
        trace.traceId,
        { isAcceptable, notes: notes.trim() }
      );
      setReviews((current) => [
        ...current.filter((review) => review.traceId !== saved.traceId),
        saved,
      ]);

      const savedTraceIds = new Set(reviewedIds);
      savedTraceIds.add(saved.traceId);
      const traceItems = tracesQuery.data ?? [];
      for (let offset = 1; offset < traceItems.length; offset += 1) {
        const nextIndex = (currentIndex + offset) % traceItems.length;
        if (!savedTraceIds.has(traceItems[nextIndex].traceId)) {
          setCurrentIndex(nextIndex);
          break;
        }
      }
    } catch (saveError) {
      setError(saveError instanceof Error ? saveError.message : String(saveError));
    } finally {
      setSaving(false);
    }
  };

  const loadError = tracesQuery.error ?? reviewsQuery.error;

  return (
    <Dialog.Root open onOpenChange={(open) => !open && onClose()}>
      <Dialog.Content
        maxWidth="960px"
        style={{ height: '90vh', maxHeight: '90vh', display: 'flex', flexDirection: 'column' }}
      >
        <Box mb="3">
          <Flex justify="between" align="center" mb="1">
            <Text size="2" weight="medium">Trace review progress</Text>
            <Text size="2" color="gray">
              {reviewsQuery.isPending || tracesQuery.isPending
                ? 'Loading…'
                : `${reviewedCount} of ${traceCount} traces judged`}
            </Text>
          </Flex>
          <Progress
            value={progressValue}
            aria-label={`Trace review progress: ${reviewedCount} of ${traceCount} traces judged`}
          />
        </Box>
        <Flex align="start" justify="between" gap="3" mb="3">
          <Box>
            <Dialog.Title>Judge evaluation traces</Dialog.Title>
            <Dialog.Description size="2" color="gray">
              {trace
                ? `Trace ${currentIndex === null ? 0 : currentIndex + 1} of ${traceCount}`
                : 'Review each uploaded trace for validity and leave your reasoning.'}
            </Dialog.Description>
          </Box>
          <Button
            type="button"
            variant="ghost"
            color="gray"
            onClick={onClose}
            aria-label="Close trace review"
          >
            <X size={16} />
          </Button>
        </Flex>

        {tracesQuery.isPending || reviewsQuery.isPending ? (
          <Text>Loading uploaded traces…</Text>
        ) : loadError ? (
          <Text role="alert" color="red">
            Could not load uploaded traces:{' '}
            {loadError instanceof Error ? loadError.message : String(loadError)}
          </Text>
        ) : currentIndex === null ? (
          <Text>Finding the first unjudged trace…</Text>
        ) : !trace ? (
          <Flex direction="column" gap="3" align="start">
            <Text color="gray">
              {traceCount === 0
                ? 'This uploaded trace collection is empty.'
                : 'All traces in this collection have been judged.'}
            </Text>
            <Button type="button" onClick={onClose}>Close</Button>
          </Flex>
        ) : (
          <>
            <Flex
              direction={{ initial: 'column', sm: 'row' }}
              gap="4"
              style={{ flex: 1, minHeight: 0 }}
            >
              <Box style={{ flex: 1, minHeight: 0, minWidth: 0, overflow: 'auto' }}>
                {traceQuery.isPending ? (
                  <Text>Loading trace content…</Text>
                ) : traceQuery.isError ? (
                  <Text role="alert" color="red">
                    Could not load trace content:{' '}
                    {traceQuery.error instanceof Error
                      ? traceQuery.error.message
                      : String(traceQuery.error)}
                  </Text>
                ) : traceQuery.data ? (
                  <Suspense fallback={<Text>Loading trace content…</Text>}>
                    <LlmContent
                      llmMessages={llmMessages}
                      selectedTraceId={trace.traceId}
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

              <Box
                width={{ initial: '100%', sm: '280px' }}
                style={{ flexShrink: 0, overflowY: 'auto' }}
              >
                <Flex role="group" aria-label="Trace navigation" align="center" justify="between" gap="2" mb="3">
                  <Button
                    type="button"
                    variant="soft"
                    disabled={currentIndex <= 0 || saving}
                    onClick={() => setCurrentIndex(currentIndex - 1)}
                  >
                    Previous
                  </Button>
                  <Text size="1" color="gray" aria-live="polite">
                    {savedReview ? 'Judged' : 'Not judged'}
                  </Text>
                  <Button
                    type="button"
                    variant="soft"
                    disabled={currentIndex >= traceCount - 1 || saving}
                    onClick={() => setCurrentIndex(Math.min(currentIndex + 1, traceCount - 1))}
                  >
                    Next
                  </Button>
                </Flex>
                <Text as="p" size="3" weight="bold" mb="1">
                  Trace validity
                </Text>
                <Text as="p" size="1" color="gray" mb="3">
                  Is this uploaded trace valid and acceptable?
                </Text>
                <Flex gap="3" mb="4">
                  <Button
                    type="button"
                    aria-label="Mark trace acceptable"
                    aria-pressed={isAcceptable === true}
                    color="green"
                    variant={isAcceptable === true ? 'solid' : 'soft'}
                    onClick={() => setIsAcceptable(true)}
                  >
                    <Check size={16} /> Acceptable
                  </Button>
                  <Button
                    type="button"
                    aria-label="Mark trace unacceptable"
                    aria-pressed={isAcceptable === false}
                    color="red"
                    variant={isAcceptable === false ? 'solid' : 'soft'}
                    onClick={() => setIsAcceptable(false)}
                  >
                    <X size={16} /> Not acceptable
                  </Button>
                </Flex>
                <Text
                  as="label"
                  htmlFor="uploaded-trace-review-notes"
                  size="2"
                  weight="medium"
                  mb="2"
                >
                  Reasoning notes
                </Text>
                <TextArea
                  id="uploaded-trace-review-notes"
                  aria-label="Reasoning notes"
                  placeholder="Explain your assessment..."
                  value={notes}
                  maxLength={4000}
                  onChange={(event) => setNotes(event.target.value)}
                  style={{ minHeight: 140, marginBottom: 'var(--space-3)' }}
                />
                {error && (
                  <Text role="alert" size="1" color="red" mb="2">
                    {error}
                  </Text>
                )}
                <Flex justify="end" gap="2">
                  <Button type="button" disabled={!canSave} onClick={() => void saveReview()}>
                    {saving ? 'Saving…' : savedReview ? 'Update judgment' : 'Submit judgment'}
                  </Button>
                </Flex>
              </Box>
            </Flex>
          </>
        )}
      </Dialog.Content>
    </Dialog.Root>
  );
}
