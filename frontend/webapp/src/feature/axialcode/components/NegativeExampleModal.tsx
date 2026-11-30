import { useState, type ReactNode } from 'react';
import {
  Badge,
  Box,
  Button,
  Callout,
  Card,
  Dialog,
  Flex,
  Grid,
  Progress,
  Spinner,
  Text,
  TextArea,
} from '@radix-ui/themes';
import { Info, Search, Sparkles } from 'lucide-react';
import {
  findAxialCodeExamples,
  generateNegativeExampleDraft,
  type AxialCodeExamplesUpdate,
} from '../../../shared/api/axialCode';
import type { AxialCode } from '../../../shared/types/axialCode';
import AxialCodeExampleConversation from './AxialCodeExampleConversation';

type Props = {
  readonly projectId: string;
  readonly projectVersionId: string;
  readonly code: AxialCode;
  readonly isSaving: boolean;
  readonly saveError?: string | null;
  readonly onSave: (examples: AxialCodeExamplesUpdate) => void;
  readonly onClose: () => void;
};

const hasText = (value?: string | null) => Boolean(value?.trim());

function progressMessage(percent: number) {
  if (percent === 0) return 'Optional. Examples help the judge apply this code more precisely.';
  if (percent < 100) return 'Good progress. Complete each example to save it.';
  return 'Both examples are complete and ready to save.';
}

type ColumnProps = {
  readonly kind: 'positive' | 'negative';
  readonly title: string;
  readonly hint: string;
  readonly trace: string;
  readonly reasoning: string;
  readonly reasoningLabel: string;
  readonly reasoningPlaceholder: string;
  readonly emptyMessage?: string;
  readonly traceEditable: boolean;
  readonly onTraceChange?: (value: string) => void;
  readonly onReasoningChange: (value: string) => void;
  readonly actions?: ReactNode;
};

function ExampleColumn({
  kind,
  title,
  hint,
  trace,
  reasoning,
  reasoningLabel,
  reasoningPlaceholder,
  emptyMessage,
  traceEditable,
  onTraceChange,
  onReasoningChange,
  actions,
}: ColumnProps) {
  const color = kind === 'positive' ? 'green' : 'red';
  return (
    <Card
      size="1"
      style={{
        background: `var(--${color}-2)`,
        border: `1px solid var(--${color}-6)`,
        borderRadius: 'var(--radius-3)',
        height: '100%',
      }}
    >
      <Flex direction="column" gap="3">
        <Box>
          <Badge color={color} variant="soft">
            {title}
          </Badge>
          <Text as="p" size="1" color="gray" mt="1">
            {hint}
          </Text>
        </Box>

        {traceEditable && (
          <Box>
            <Text as="div" size="2" weight="bold" mb="1">
              Conversation
            </Text>
            <TextArea
              aria-label={`${title} conversation`}
              placeholder={'User: ...\nAssistant: ...'}
              value={trace}
              onChange={(event) => onTraceChange?.(event.target.value)}
              rows={5}
              maxLength={1100}
            />
          </Box>
        )}

        {hasText(trace) ? (
          <AxialCodeExampleConversation trace={trace} />
        ) : (
          !traceEditable &&
          emptyMessage && (
            <Text size="2" color="gray">
              {emptyMessage}
            </Text>
          )
        )}

        <Box>
          <Text as="div" size="2" weight="bold" mb="1">
            {reasoningLabel}
          </Text>
          <TextArea
            aria-label={reasoningLabel}
            placeholder={reasoningPlaceholder}
            value={reasoning}
            onChange={(event) => onReasoningChange(event.target.value)}
            rows={3}
            maxLength={1000}
          />
        </Box>

        {actions && (
          <Flex gap="2" wrap="wrap">
            {actions}
          </Flex>
        )}
      </Flex>
    </Card>
  );
}

export default function NegativeExampleModal({
  projectId,
  projectVersionId,
  code,
  isSaving,
  saveError,
  onSave,
  onClose,
}: Props) {
  const [positiveTrace, setPositiveTrace] = useState(code.positiveExampleTrace ?? '');
  const [positiveReasoning, setPositiveReasoning] = useState(code.positiveExampleReasoning ?? '');
  const [negativeTrace, setNegativeTrace] = useState(code.negativeExampleTrace ?? '');
  const [negativeReasoning, setNegativeReasoning] = useState(code.negativeExampleReasoning ?? '');
  // A trace taken from the real data is shown read-only; generated or own text is editable.
  const [negativeIsReal, setNegativeIsReal] = useState(false);
  const [searched, setSearched] = useState(false);
  const [isFinding, setIsFinding] = useState(false);
  const [isGenerating, setIsGenerating] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const positiveComplete = hasText(positiveTrace) && hasText(positiveReasoning);
  const negativeComplete = hasText(negativeTrace) && hasText(negativeReasoning);
  const positivePartial =
    (hasText(positiveTrace) || hasText(positiveReasoning)) && !positiveComplete;
  const negativePartial =
    (hasText(negativeTrace) || hasText(negativeReasoning)) && !negativeComplete;

  const filled = [positiveTrace, positiveReasoning, negativeTrace, negativeReasoning].filter(
    hasText
  ).length;
  const percent = filled * 25;

  const hasSaved = hasText(code.positiveExampleTrace) || hasText(code.negativeExampleTrace);
  const started = searched || filled > 0;
  const busy = isFinding || isGenerating || isSaving;
  const canSave =
    (positiveComplete || negativeComplete) && !positivePartial && !negativePartial && !busy;

  const getExamples = async () => {
    if (!code.axialCodeId) {
      setError('This axial code has no id, so examples cannot be looked up.');
      return;
    }
    setError(null);
    setIsFinding(true);
    try {
      const found = await findAxialCodeExamples(projectId, projectVersionId, code.axialCodeId);
      setPositiveTrace(found.positive?.trace ?? '');
      setPositiveReasoning(found.positive?.reasoning ?? '');
      setNegativeTrace(found.negative?.trace ?? '');
      setNegativeReasoning('');
      setNegativeIsReal(Boolean(found.negative));
      setSearched(true);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setIsFinding(false);
    }
  };

  const generateNegative = async () => {
    setError(null);
    setIsGenerating(true);
    try {
      const generated = await generateNegativeExampleDraft(projectId, projectVersionId, {
        label: code.label,
        description: code.description,
        judgeGuidelines: code.judgeGuidelines ?? '',
        positiveExampleTrace: hasText(positiveTrace) ? positiveTrace : code.positiveExampleTrace,
      });
      setNegativeTrace(generated.trace);
      setNegativeReasoning(generated.reasoning);
      setNegativeIsReal(false);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setIsGenerating(false);
    }
  };

  const writeOwnNegative = () => {
    setNegativeTrace('');
    setNegativeReasoning('');
    setNegativeIsReal(false);
  };

  const save = () => {
    if (!canSave) return;
    onSave({
      positive: positiveComplete
        ? { trace: positiveTrace.trim(), reasoning: positiveReasoning.trim() }
        : null,
      negative: negativeComplete
        ? { trace: negativeTrace.trim(), reasoning: negativeReasoning.trim() }
        : null,
    });
  };

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open && !isSaving) onClose();
      }}
    >
      <Dialog.Content maxWidth="1040px" style={{ maxHeight: '90vh', overflowY: 'auto' }}>
        <Flex direction="column" gap="4">
          <Box>
            <Dialog.Title>{hasSaved ? 'Edit examples' : 'Add examples'}</Dialog.Title>
            <Dialog.Description size="2" color="gray" mt="1">
              For the axial code <Text weight="bold">{code.label}</Text>
            </Dialog.Description>
          </Box>

          <Callout.Root size="1" color="blue" variant="soft">
            <Callout.Icon>
              <Info size={16} />
            </Callout.Icon>
            <Callout.Text>
              <Text as="span" weight="bold" style={{ display: 'block', marginBottom: 4 }}>
                Why add examples?
              </Text>
              A positive example shows a conversation that clearly has this behavior. A negative
              example shows one that looks related but does not. Side by side, they tell the judge
              where the code ends, which reduces false positives on near misses.
              <Text as="span" style={{ display: 'block', marginTop: 8 }}>
                Generated codes start without examples. Adding them is optional, and you can change
                or remove them at any time, for example when the judge applies this code too
                broadly.
              </Text>
            </Callout.Text>
          </Callout.Root>

          {!started ? (
            <Card size="2" style={{ border: '1px dashed var(--gray-7)' }}>
              <Flex direction="column" gap="3" align="start">
                <Box>
                  <Text as="div" size="3" weight="bold">
                    Start from your own data
                  </Text>
                  <Text as="p" size="2" color="gray" mt="1" style={{ maxWidth: 620 }}>
                    We pick a trace that belongs to this code and check that it shows the behavior.
                    Then we look for a related trace that does not, as a negative example. You
                    review both before anything is saved.
                  </Text>
                </Box>
                <Flex gap="2" align="center">
                  <Button type="button" onClick={() => void getExamples()} disabled={isFinding}>
                    {isFinding ? <Spinner /> : <Search size={14} />}
                    {isFinding ? 'Looking for examples…' : 'Get examples'}
                  </Button>
                  <Button
                    type="button"
                    variant="soft"
                    color="gray"
                    disabled={isFinding}
                    onClick={() => setSearched(true)}
                  >
                    Write them myself
                  </Button>
                </Flex>
              </Flex>
            </Card>
          ) : (
            <>
              <Flex justify="between" align="end" gap="4" wrap="wrap">
                <Box style={{ flex: 1, minWidth: 260 }}>
                  <Flex justify="between" align="center" mb="1">
                    <Text size="2" weight="bold">
                      Example completion
                    </Text>
                    <Text size="2" weight="bold">
                      {percent}%
                    </Text>
                  </Flex>
                  <Progress value={percent} size="2" />
                  <Text as="p" size="1" color="gray" mt="1">
                    {progressMessage(percent)}
                  </Text>
                </Box>
                <Button
                  type="button"
                  size="1"
                  variant="soft"
                  disabled={busy}
                  onClick={() => void getExamples()}
                >
                  {isFinding ? <Spinner /> : <Search size={12} />}
                  {isFinding ? 'Looking…' : 'Find new examples'}
                </Button>
              </Flex>

              {error && (
                <Text role="alert" color="red" size="2">
                  {error}
                </Text>
              )}

              <Grid columns={{ initial: '1', md: '2' }} gap="3">
                <ExampleColumn
                  kind="positive"
                  title="Positive example · shows the behavior"
                  hint="A real trace from this code. Check that it clearly demonstrates the behavior."
                  trace={positiveTrace}
                  reasoning={positiveReasoning}
                  reasoningLabel="Why does this show the behavior?"
                  reasoningPlaceholder="Briefly explain what makes this a good example."
                  emptyMessage="No suitable trace was found for this code. Use “Find new examples” to try again."
                  traceEditable={false}
                  onReasoningChange={setPositiveReasoning}
                />

                <ExampleColumn
                  kind="negative"
                  title="Negative example · does not show the behavior"
                  hint={
                    negativeIsReal
                      ? 'A real trace that looks related. If it does not show the behavior, explain why. Otherwise, replace it.'
                      : 'Write a related conversation that clearly lacks the behavior, or generate a draft.'
                  }
                  trace={negativeTrace}
                  reasoning={negativeReasoning}
                  reasoningLabel="Why does this not show the behavior?"
                  reasoningPlaceholder="Briefly explain what is missing."
                  traceEditable={!negativeIsReal}
                  onTraceChange={setNegativeTrace}
                  onReasoningChange={setNegativeReasoning}
                  actions={
                    <>
                      <Button
                        type="button"
                        size="1"
                        variant="soft"
                        disabled={busy}
                        onClick={() => void generateNegative()}
                      >
                        {isGenerating ? <Spinner /> : <Sparkles size={12} />}
                        {isGenerating
                          ? 'Generating…'
                          : hasText(negativeTrace)
                            ? 'Replace with a generated draft'
                            : 'Generate a draft'}
                      </Button>
                      {negativeIsReal && (
                        <Button
                          type="button"
                          size="1"
                          variant="soft"
                          color="gray"
                          disabled={busy}
                          onClick={writeOwnNegative}
                        >
                          Write my own instead
                        </Button>
                      )}
                    </>
                  }
                />
              </Grid>
            </>
          )}

          {!started && error && (
            <Text role="alert" color="red" size="2">
              {error}
            </Text>
          )}

          {saveError && (
            <Text role="alert" color="red">
              {saveError}
            </Text>
          )}

          <Flex gap="3" justify="between" align="center">
            <Box>
              {hasSaved && (
                <Button
                  type="button"
                  variant="soft"
                  color="red"
                  disabled={busy}
                  onClick={() => onSave({ positive: null, negative: null })}
                >
                  Remove all examples
                </Button>
              )}
            </Box>
            <Flex gap="3" align="center">
              {(positivePartial || negativePartial) && (
                <Text size="1" color="amber">
                  Fill in both fields of an example to save it.
                </Text>
              )}
              <Button
                type="button"
                variant="soft"
                color="gray"
                disabled={isSaving}
                onClick={onClose}
              >
                Cancel
              </Button>
              <Button type="button" disabled={!canSave} onClick={save}>
                {isSaving ? 'Saving…' : 'Save examples'}
              </Button>
            </Flex>
          </Flex>
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
