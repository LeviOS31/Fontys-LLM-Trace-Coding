import { lazy, Suspense, useMemo, useState } from 'react';
import { Badge, Box, Button, Dialog, Flex, Text, TextArea } from '@radix-ui/themes';
import { useQuery } from '@tanstack/react-query';
import { getTrace } from '../../../shared/api/traces';
import { getLlmMessages } from '../../opencode/traceGroup/LLM/traceMessages';
import type { JudgeResult } from '../hooks/judgeUtils';
import { Check, X } from 'lucide-react';

const LlmContent = lazy(() =>
  import('../../opencode/traceGroup/LLM/LlmContent').then((module) => ({
    default: module.LlmContent,
  }))
);

type Props = {
  readonly projectId: string;
  readonly versionId: string;
  readonly results: JudgeResult[];
  readonly onClose: () => void;
};

export default function JudgeEvaluation({ projectId, versionId, results, onClose }: Props) {
  const [currentIndex, setCurrentIndex] = useState(0);
  const [reasoningInput, setReasoningInput] = useState('');
  const [verdictReview, setVerdictReview] = useState<'correct' | 'incorrect' | null>(null);
  const [reasoningReview, setReasoningReview] = useState<'accepted' | 'rejected' | null>(null);
  const selectedResult = results[currentIndex];
  const traceId = selectedResult?.traceId ?? '';

  const contentQuery = useQuery({
    queryKey: ['judgeEvaluationTraceContent', projectId, versionId, traceId],
    queryFn: ({ signal }) => getTrace(projectId, versionId, traceId, signal),
    retry: false,
  });

  const trace = contentQuery.data;
  const llmMessages = useMemo(() => (trace ? getLlmMessages([trace]) : []), [trace]);
  const verdictTone =
    selectedResult?.verdict?.toLowerCase() === 'true'
      ? 'green'
      : selectedResult?.verdict?.toLowerCase() === 'false'
        ? 'red'
        : 'gray';

  const finishCurrentTrace = () => {
    if (currentIndex >= results.length - 1) {
      onClose();
      return;
    }

    setCurrentIndex((index) => index + 1);
    setVerdictReview(null);
    setReasoningReview(null);
    setReasoningInput('');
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
            verdictReview !== null &&
            reasoningReview !== null
          ) {
            event.preventDefault();
            finishCurrentTrace();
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
        <Flex align="start" justify="between" gap="3" mb="3">
          <Box>
            <Dialog.Title>Evaluate results</Dialog.Title>
            <Dialog.Description size="2" color="gray">
              Trace {currentIndex + 1} of {results.length}: {traceId}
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
            {contentQuery.isPending ? (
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
            width={{ initial: '100%', sm: '280px' }}
            style={{
              flexShrink: 0,
              minWidth: 0,
              overflowY: 'hidden',
              padding: 'var(--space-4)',
            }}>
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
              <Flex align="center" justify="between" gap="3" mb="3" style={{marginLeft: '20px', marginRight: '20px'}}>
                <Button
                  type="button"
                  aria-label="Accept verdict"
                  aria-pressed={verdictReview === 'correct'}
                  onClick={() => setVerdictReview('correct')}
                  color="green"
                  variant={verdictReview === 'correct' ? 'solid' : 'soft'}
                >
                  <Check />
                </Button>
                <Button
                  type="button"
                  aria-label="Reject verdict"
                  aria-pressed={verdictReview === 'incorrect'}
                  onClick={() => setVerdictReview('incorrect')}
                  color="red"
                  variant={verdictReview === 'incorrect' ? 'solid' : 'soft'}
                >
                  <X />
                </Button>
              </Flex>
              </Box>
              <Box
                pt="3"
                style={{ borderTop: '1px solid var(--gray-6)' }}
              >
                <Text as="p" size="3" weight="bold" mb="1">
                  Reasoning review
                </Text>
                <Text as="p" size="1" color="gray" mb="3">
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
                <Text as="p" size="2" weight="medium" mb="2">
                  Is the reasoning acceptable?
                </Text>
              <Flex
                role="group"
                aria-label="Reasoning review"
                justify="between"
                style={{
                  marginLeft: "15px",
                  marginRight: "15px",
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
                >
                  <Check />
                </Button>
                <Button
                  type="button"
                  aria-label="Reject reasoning"
                  aria-pressed={reasoningReview === 'rejected'}
                  onClick={() => setReasoningReview('rejected')}
                  color="red"
                  variant={reasoningReview === 'rejected' ? 'solid' : 'soft'}
                >
                  <X />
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
                  disabled={reasoningReview === 'accepted'}
                  resize="vertical"
                  style={{
                    minHeight: 120,
                    lineHeight: 1.5,
                    borderRadius: 'var(--radius-3)',
                    backgroundColor: 'var(--gray-1)',
                  }}
                />
              </Flex>
              </Box>
            </Box>
          )}
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
