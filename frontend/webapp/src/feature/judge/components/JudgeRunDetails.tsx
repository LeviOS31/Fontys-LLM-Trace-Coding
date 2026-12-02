import { useState } from 'react';
import { Box, Button, Card, Code, Flex, Grid, SegmentedControl, Text } from '@radix-ui/themes';
import { ArrowLeft, Check, Copy } from 'lucide-react';
import {
  formatConfidence,
  formatConsistency,
  formatDate,
  formatPercent,
  hasConfidence,
  LOW_CONFIDENCE,
  statsFromCounts,
  type JudgeResult,
  type JudgeRunListItem,
} from '../hooks/judgeUtils';
import ResultCard from './ResultCard';
import { SectionHead, SummaryStat } from './Primitives';
import JudgeTraceDialog from './JudgeTraceDialog';

type View = 'formatted' | 'raw';

type Props = {
  readonly run: JudgeRunListItem;
  readonly projectId: string;
  readonly versionId: string;
  readonly results: JudgeResult[] | null;
  readonly resultsLoading: boolean;
  readonly onBack: () => void;
};

export default function JudgeRunDetails({
  run,
  projectId,
  versionId,
  results,
  resultsLoading,
  onBack,
}: Props) {
  const [view, setView] = useState<View>('formatted');
  const [copied, setCopied] = useState(false);
  const [selectedTraceId, setSelectedTraceId] = useState<string | null>(null);

  const stats = statsFromCounts(run);
  const showConfidence = hasConfidence(run.averageConfidence);
  const showConsistency = hasConfidence(run.averageConsistency);
  // 4 base stats plus 2 per metric: 6 stats fit 3 columns, 4 or 8 fit 4.
  const statCount = 4 + (showConfidence ? 2 : 0) + (showConsistency ? 2 : 0);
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
        <Flex align="center" gap="3" mt="1" wrap="wrap">
          <Text size="2" color="gray">
            {formatDate(run.createdAt)}
          </Text>
          <Code size="1" color="gray" variant="ghost">
            {run.judgeRunId}
          </Code>
        </Flex>
      </Box>

      <Box>
        <SectionHead title="Summary" />
        <Card>
          <Grid columns={{ initial: '2', sm: statCount % 4 === 0 ? '4' : '3' }} gap="4">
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
            {showConfidence && (
              <>
                <SummaryStat
                  label="Average confidence"
                  value={formatConfidence(run.averageConfidence!)}
                />
                <SummaryStat
                  label={`Low confidence (<${formatConfidence(LOW_CONFIDENCE)})`}
                  value={run.lowConfidenceCount ?? 0}
                />
              </>
            )}
            {showConsistency && (
              <>
                <SummaryStat
                  label="Average consistency"
                  value={formatConsistency(run.averageConsistency!)}
                />
                <SummaryStat label="Inconsistent results" value={run.inconsistentCount ?? 0} />
              </>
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
            {results.map((r) => (
              <ResultCard key={r.traceId} result={r} onOpen={() => setSelectedTraceId(r.traceId)} />
            ))}
          </Flex>
        )}
      </Box>
      {selectedTraceId && (
        <JudgeTraceDialog
          projectId={projectId}
          versionId={versionId}
          traceId={selectedTraceId}
          onClose={() => setSelectedTraceId(null)}
        />
      )}
    </>
  );
}
