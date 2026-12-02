import { Badge, Box, Callout, Card, Flex, Text } from '@radix-ui/themes';
import { AlertCircle } from 'lucide-react';
import {
  agreementLabel,
  confidenceColor,
  consistencyColor,
  formatConfidence,
  formatConsistency,
  hasConfidence,
  isOk,
  isTrue,
  type JudgeRepetition,
  type JudgeResult,
} from '../hooks/judgeUtils';

function RepetitionBadge({ repetition, index }: { readonly repetition: JudgeRepetition; readonly index: number }) {
  const ok = repetition.status.toLowerCase() === 'success';
  const verdict = repetition.verdict?.toLowerCase();
  return (
    <Badge
      color={!ok ? 'gray' : verdict === 'true' ? 'green' : 'red'}
      variant="outline"
      size="1"
      title={ok ? (repetition.reasoning ?? undefined) : (repetition.error ?? undefined)}
    >
      #{index + 1} {ok ? repetition.verdict : 'Failed'}
    </Badge>
  );
}

export default function ResultCard({
  result,
  onOpen,
}: {
  readonly result: JudgeResult;
  readonly onOpen: () => void;
}) {
  return (
    <Card asChild>
      <button
        type="button"
        aria-label={`View LLM content for trace ${result.traceId}`}
        onClick={onOpen}
        style={{ width: '100%', textAlign: 'left', cursor: 'pointer' }}
      >
        <Flex direction="column" gap="3">
          <Flex align="start" justify="between" gap="3" wrap="wrap">
            <Box>
              <Text as="p" size="1" color="gray">
                {result.judgingTrace ? 'Trace' : 'Raw LLM output'}
              </Text>
              <p
                style={{
                  backgroundColor: result.judgingTrace ? 'var(--green-3)' : 'var(--blue-3)',
                  color: result.judgingTrace ? 'var(--green-11)' : 'var(--blue-11)',
                  fontSize: '0.75em',
                  padding: '0',
                  margin: '0',
                }}
              >{result.traceId}</p>
            </Box>
            <Flex gap="2">
              <Badge color={isTrue(result) ? 'green' : 'red'} variant="soft" size="2">
                Verdict: {result.verdict ?? '–'}
              </Badge>
              <Badge color={isOk(result) ? 'green' : 'red'} variant="soft" size="2">
                {result.status}
              </Badge>
              {hasConfidence(result.confidence) && (
                <Badge
                  color={confidenceColor(result.confidence)}
                  variant="soft"
                  size="2"
                  title="Probability the judge gave to its verdict"
                >
                  Confidence: {formatConfidence(result.confidence)}
                </Badge>
              )}
              {hasConfidence(result.consistency) && (
                <Badge
                  color={consistencyColor(result.consistency)}
                  variant="soft"
                  size="2"
                  title="Share of the repeated judgements that gave the same verdict"
                >
                  Consistency: {formatConsistency(result.consistency)} (
                  {result.isTie ? 'tie' : agreementLabel(result)})
                </Badge>
              )}
            </Flex>
          </Flex>

          {result.repetitions && result.repetitions.length > 0 && (
            <Flex align="center" gap="1" wrap="wrap" aria-label="Repeated verdicts">
              <Text size="1" color="gray" mr="1">
                Repetitions:
              </Text>
              {result.repetitions.map((repetition, index) => (
                // The repetitions never reorder, so the index is a stable key.
                <RepetitionBadge key={index} repetition={repetition} index={index} />
              ))}
            </Flex>
          )}

          {result.reasoning && (
            <Text as="p" size="2" style={{ maxWidth: 720, whiteSpace: 'pre-wrap' }}>
              {result.reasoning}
            </Text>
          )}

          {result.error && (
            <Callout.Root color="red" size="1">
              <Callout.Icon>
                <AlertCircle size={16} />
              </Callout.Icon>
              <Callout.Text>{result.error}</Callout.Text>
            </Callout.Root>
          )}
        </Flex>
      </button>
    </Card>
  );
}
