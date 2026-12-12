import { useMemo, useState } from 'react';
import { Box, Button, Card, Code, Flex, Grid, SegmentedControl, Text } from '@radix-ui/themes';
import { useQuery } from '@tanstack/react-query';
import { ArrowLeft, Check, Copy, Sparkles } from 'lucide-react';
import { getEvaluatedTraceIds } from '../../../shared/api/judgeFeedback';
import {
  formatConfidence,
  formatConsistency,
  formatDate,
  formatPercent,
  hasValue,
  statsFromCounts,
  type JudgeResult,
  type JudgeRunListItem,
} from '../hooks/judgeUtils';
import ResultCard from './ResultCard';
import { SectionHead, SummaryStat } from './Primitives';
import JudgeTraceDialog from './JudgeTraceDialog';
import JudgeEvaluation, { type JudgeEvaluationFeedback } from './JudgeEvalutation';
import ImproveJudgeTemplateModal from './ImproveJudgeTemplateModal';
import styles from './JudgeRunPanel.module.css';

type View = 'formatted' | 'raw';

type Props = {
  readonly run: JudgeRunListItem;
  readonly judgeCollectionId: string;
  readonly projectId: string;
  readonly versionId: string;
  readonly results: JudgeResult[] | null;
  readonly resultsLoading: boolean;
  readonly onBack: () => void;
  readonly evaluating: boolean;
  readonly onRunImprovedTemplate: () => void;
};

export default function JudgeRunDetails({
  run,
  judgeCollectionId,
  projectId,
  versionId,
  results,
  resultsLoading,
  onBack,
  evaluating,
  onRunImprovedTemplate,
}: Props) {
  const [view, setView] = useState<View>('formatted');
  const [copied, setCopied] = useState(false);
  const [selectedTraceId, setSelectedTraceId] = useState<string | null>(null);
  const [evaluatingResults, setEvaluatingResults] = useState(false);
  const [evaluationTraceId, setEvaluationTraceId] = useState<string | null>(null);
  const [improvingTemplate, setImprovingTemplate] = useState(false);
  const [newlyEvaluatedTraceIds, setNewlyEvaluatedTraceIds] = useState<Set<string>>(
    () => new Set()
  );
  const [savedFeedbackByTraceId, setSavedFeedbackByTraceId] = useState<
    Record<string, JudgeEvaluationFeedback>
  >({});

  const feedbackQuery = useQuery({
    queryKey: ['judgeEvaluationFeedback', projectId, versionId, judgeCollectionId, run.judgeRunId],
    queryFn: ({ signal }) =>
      getEvaluatedTraceIds(
        { projectId, versionId, judgeCollectionId, judgeRunId: run.judgeRunId },
        signal
      ),
    retry: false,
    staleTime: 0,
    refetchOnMount: 'always',
    refetchOnWindowFocus: false,
  });

  const evaluatedTraceIds = useMemo(() => {
    const traceIds = new Set(feedbackQuery.data ?? []);
    newlyEvaluatedTraceIds.forEach((traceId) => traceIds.add(traceId));
    return traceIds;
  }, [feedbackQuery.data, newlyEvaluatedTraceIds]);
  const judgeTemplateId =
    run.judgeTemplateId ?? results?.find((result) => result.judgeTemplateId)?.judgeTemplateId;
  const markTraceEvaluated = (traceId: string, feedback: JudgeEvaluationFeedback) => {
    setNewlyEvaluatedTraceIds((current) => new Set(current).add(traceId));
    setSavedFeedbackByTraceId((current) => ({ ...current, [traceId]: feedback }));
  };

  const stats = statsFromCounts(run);
  const showConfidence = hasValue(run.averageConfidence);
  const showConsistency = hasValue(run.averageConsistency);
  // 4 base stats, 2 for consistency and 1 for confidence: 6 stats fit 3 columns, otherwise 4.
  const statCount = 4 + (showConsistency ? 2 : 0) + (showConfidence ? 1 : 0);
  const rawJson = JSON.stringify({ judgeRunId: run.judgeRunId, results }, null, 2);

  const copyJson = async () => {
    if (!results) return;
    try {
      await navigator.clipboard.writeText(rawJson);
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    } catch {
      // Ignore clipboard unavailable error
    }
  };

  return (
    <>
      <Box>
        <Flex align="center" justify="between">
          <Button variant="ghost" color="gray" size="2" onClick={onBack}>
            <ArrowLeft size={14} />
            All judge runs
          </Button>
        </Flex>
        <Text as="p" size="5" weight="bold" mt="3">
          {run.name ?? 'Judge run'}
        </Text>
        <Flex align="center" justify="between" gap="3" mt="1" wrap="wrap">
          <div>
          <Text size="2" color="gray"
          style={{
            marginRight: '10px',
          }}>
            {formatDate(run.createdAt)}
          </Text>
          <Code size="1" color="gray" variant="ghost">
            {run.judgeRunId}
          </Code>
          </div>
          {
            evaluating ?
            <Flex gap="2" align="center">
              <Button
                className={styles.testingButton}
                onClick={() => {
                  if (evaluatingResults) {
                    setEvaluatingResults(false);
                  } else {
                    setEvaluationTraceId(null);
                    setEvaluatingResults(true);
                  }
                }}
                disabled={
                  !results?.length ||
                  feedbackQuery.isPending ||
                  feedbackQuery.isFetching ||
                  feedbackQuery.isError
                }
                style={{
                  alignSelf: 'flex-start',
                }}
              >
                evaluate results
              </Button>
              {evaluatedTraceIds.size > 0 && (
                <Button
                  type="button"
                  variant="soft"
                  onClick={() => setImprovingTemplate(true)}
                  disabled={!judgeTemplateId}
                >
                  <Sparkles size={15} />
                  Improve the Judge
                </Button>
              )}
            </Flex>
            : null
          }
        </Flex>
      </Box>

      <Box>
        <SectionHead title="Summary" />
        <Card>
          <Grid columns={{ initial: '2', sm: statCount % 3 === 0 ? '3' : '4' }} gap="4">
            <SummaryStat label="Results" value={stats.total} />
            <SummaryStat
              label="Verdict true"
              value={`${stats.trueCount} (${formatPercent(stats.trueRate)})`}
            />
            <SummaryStat
              label="Verdict false"
              value={`${stats.falseCount} (${formatPercent(stats.falseRate)})`}
            />
            <SummaryStat label="Failed" value={stats.failedCount} />
            {showConsistency && (
              <>
                <SummaryStat
                  label="Average consistency"
                  value={formatConsistency(run.averageConsistency!)}
                />
                <SummaryStat label="Inconsistent results" value={run.inconsistentCount ?? 0} />
              </>
            )}
            {showConfidence && (
              <SummaryStat label="Average confidence" value={formatConfidence(run.averageConfidence!)} />
            )}
          </Grid>
        </Card>
      </Box>

      <Box pb="9">
        <Flex align="end" justify="between" mb="3" gap="3" wrap="wrap">
          <SectionHead title="Results" subtitle="One card per trace." />
          <Flex gap="2" align="center">
            <SegmentedControl.Root
              size="1"
              value={view}
              onValueChange={(v) => setView(v as View)}
              aria-label="Response view"
            >
              <SegmentedControl.Item value="formatted">Formatted</SegmentedControl.Item>
              <SegmentedControl.Item value="raw">JSON</SegmentedControl.Item>
            </SegmentedControl.Root>
            <Button
              type="button"
              variant="soft"
              color="gray"
              size="1"
              onClick={copyJson}
              disabled={!results}
            >
              {copied ? <Check size={14} /> : <Copy size={14} />}
              {copied ? 'Copied' : 'Copy'}
            </Button>
          </Flex>
        </Flex>

        {feedbackQuery.isPending || feedbackQuery.isFetching ? (
          <Text as="p" size="2" color="gray" mb="3">
            Checking evaluation status…
          </Text>
        ) : feedbackQuery.isError ? (
          <Flex align="center" gap="2" mb="3">
            <Text role="alert" size="2" color="red">
              {feedbackQuery.error instanceof Error
                ? feedbackQuery.error.message
                : String(feedbackQuery.error)}
            </Text>
            <Button type="button" size="1" variant="soft" onClick={() => feedbackQuery.refetch()}>
              Retry
            </Button>
          </Flex>
        ) : null}

        {resultsLoading || !results ? (
          <Text as="p" size="2" color="gray">
            Loading results…
          </Text>
        ) : view === 'raw' ? (
          <Card>
            <pre style={{ margin: 0, overflowX: 'auto', fontSize: 'var(--font-size-1)' }}>
              {rawJson}
            </pre>
          </Card>
        ) : results.length === 0 ? (
          <Text as="p" size="2" color="gray">
            This judge run contains no judged traces.
          </Text>
        ) : (
          <Flex direction="column" gap="3">
            {results.map((result) => (
              <ResultCard
                key={result.traceId}
                result={result}
                isEvaluated={evaluatedTraceIds.has(result.traceId)}
                onOpen={() => {
                  if (evaluating) {
                    setSelectedTraceId(null);
                    setEvaluationTraceId(result.traceId);
                    setEvaluatingResults(true);
                  } else {
                    setEvaluatingResults(false);
                    setSelectedTraceId(result.traceId);
                  }
                }}
              />
            ))}
          </Flex>
        )}
      </Box>
      {evaluatingResults && results ? (
        <JudgeEvaluation
          key={run.judgeRunId}
          projectId={projectId}
          versionId={versionId}
          judgeCollectionId={judgeCollectionId}
          judgeRunId={run.judgeRunId}
          judgeTemplateId={run.judgeTemplateId}
          evaluatedTraceIds={evaluatedTraceIds}
          onTraceEvaluated={markTraceEvaluated}
          results={results}
          initialTraceId={evaluationTraceId ?? undefined}
          savedFeedback={
            evaluationTraceId ? savedFeedbackByTraceId[evaluationTraceId] : undefined
          }
          continueAfterSubmit={evaluationTraceId === null}
          onClose={() => {
            setEvaluatingResults(false);
            setEvaluationTraceId(null);
          }}
        />
      ) : improvingTemplate && judgeTemplateId ? (
        <ImproveJudgeTemplateModal
          projectId={projectId}
          versionId={versionId}
          judgeCollectionId={judgeCollectionId}
          judgeRunId={run.judgeRunId}
          judgeTemplateId={judgeTemplateId}
          onClose={() => setImprovingTemplate(false)}
          onRunImprovedTemplate={onRunImprovedTemplate}
          canRunImprovedTemplate={Boolean(results?.length && judgeTemplateId)}
        />
      ) : selectedTraceId ? (
        <JudgeTraceDialog
          projectId={projectId}
          versionId={versionId}
          traceId={selectedTraceId}
          onClose={() => setSelectedTraceId(null)}
        />
      ) : null}
    </>
  );
}
