import { useMemo, useState } from 'react';
import {
  Badge,
  Box,
  Button,
  Callout,
  Card,
  Dialog,
  Flex,
  Grid,
  Heading,
  Progress,
  Text,
  TextArea,
} from '@radix-ui/themes';
import { CheckCircle2, Circle, CircleDashed, Info, Sparkles } from 'lucide-react';
import { generateNegativeExampleDraft } from '../../../shared/api/axialCode';
import type { AxialCode } from '../../../shared/types/axialCode';
import AxialCodeExampleConversation from './AxialCodeExampleConversation';

type Props = {
  readonly mode: 'create' | 'edit';
  readonly projectId: string;
  readonly projectVersionId: string;
  readonly axialCodes: AxialCode[];
  readonly isSaving: boolean;
  readonly saveError?: string | null;
  readonly onComplete: (axialCodes: AxialCode[]) => void;
  readonly onCancel?: () => void;
};

type ExampleDraft = {
  readonly source: 'real' | 'generated';
  readonly trace: string;
  readonly reasoning: string;
};

const hasText = (value?: string | null) => Boolean(value?.trim());
const isComplete = (code: AxialCode) =>
  hasText(code.negativeExampleTrace) && hasText(code.negativeExampleReasoning);
const hasAny = (code: AxialCode) =>
  hasText(code.negativeExampleTrace) || hasText(code.negativeExampleReasoning);

function withIndex(set: Set<number>, index: number, present: boolean) {
  const next = new Set(set);
  if (present) next.add(index);
  else next.delete(index);
  return next;
}

function initialSuggestions(mode: Props['mode'], codes: AxialCode[]): Record<number, ExampleDraft> {
  if (mode === 'edit') return {};
  return Object.fromEntries(
    codes.flatMap<[number, ExampleDraft]>((code, i) =>
      hasText(code.negativeExampleTrace)
        ? [[i, { source: 'real', trace: code.negativeExampleTrace ?? '', reasoning: '' }]]
        : []
    )
  );
}

function progressMessage(percent: number) {
  if (percent === 0) return 'Optional. Each example you add gives the judge more to work with.';
  if (percent < 100) return 'Good start. Every additional field improves the code.';
  return 'Every code has a complete example.';
}

export default function NegativeExampleReview({
  mode,
  projectId,
  projectVersionId,
  axialCodes,
  isSaving,
  saveError,
  onComplete,
  onCancel,
}: Props) {
  // In create mode a trace without reasoning is only a suggestion, not a saved example.
  const [reviewedCodes, setReviewedCodes] = useState<AxialCode[]>(() =>
    mode === 'create'
      ? axialCodes.map((c) => ({ ...c, negativeExampleTrace: '', negativeExampleReasoning: '' }))
      : axialCodes
  );
  const [suggestions, setSuggestions] = useState<Record<number, ExampleDraft>>(() =>
    initialSuggestions(mode, axialCodes)
  );
  const [index, setIndex] = useState(0);
  const [composing, setComposing] = useState<Set<number>>(new Set());
  const [openTrace, setOpenTrace] = useState<Set<number>>(new Set());
  const [realTraces, setRealTraces] = useState<Set<number>>(new Set());
  const [generating, setGenerating] = useState<Set<number>>(new Set());
  const [errors, setErrors] = useState<Record<number, string>>({});

  const code = reviewedCodes[index];

  const { percent, completeCount, incompleteCount } = useMemo(() => {
    const filled = reviewedCodes.reduce(
      (n, c) =>
        n + Number(hasText(c.negativeExampleTrace)) + Number(hasText(c.negativeExampleReasoning)),
      0
    );
    return {
      percent: reviewedCodes.length ? Math.round((filled / (reviewedCodes.length * 2)) * 100) : 0,
      completeCount: reviewedCodes.filter(isComplete).length,
      incompleteCount: reviewedCodes.filter((c) => hasAny(c) && !isComplete(c)).length,
    };
  }, [reviewedCodes]);

  if (!code) return null;

  const updateCode = (i: number, patch: Partial<AxialCode>) =>
    setReviewedCodes((prev) => prev.map((c, ci) => (ci === i ? { ...c, ...patch } : c)));

  const generateSuggestion = async (i: number) => {
    const axialCode = reviewedCodes[i];
    setErrors((prev) => ({ ...prev, [i]: '' }));
    setGenerating((prev) => withIndex(prev, i, true));
    try {
      const generated = await generateNegativeExampleDraft(projectId, projectVersionId, {
        label: axialCode.label,
        description: axialCode.description,
        judgeGuidelines: axialCode.judgeGuidelines ?? '',
        positiveExampleTrace: axialCode.positiveExampleTrace,
      });
      setSuggestions((prev) => ({ ...prev, [i]: { source: 'generated', ...generated } }));
    } catch (error) {
      setErrors((prev) => ({
        ...prev,
        [i]: error instanceof Error ? error.message : String(error),
      }));
    } finally {
      setGenerating((prev) => withIndex(prev, i, false));
    }
  };

  const discardSuggestion = (i: number) =>
    setSuggestions((prev) => {
      const next = { ...prev };
      delete next[i];
      return next;
    });

  const acceptSuggestion = (i: number) => {
    const suggestion = suggestions[i];
    if (!suggestion) return;
    updateCode(i, {
      negativeExampleTrace: suggestion.trace,
      negativeExampleReasoning: suggestion.reasoning,
    });
    setRealTraces((prev) => withIndex(prev, i, suggestion.source === 'real'));
    discardSuggestion(i);
  };

  const removeExample = (i: number) => {
    updateCode(i, { negativeExampleTrace: '', negativeExampleReasoning: '' });
    setComposing((prev) => withIndex(prev, i, false));
    setOpenTrace((prev) => withIndex(prev, i, false));
    setRealTraces((prev) => withIndex(prev, i, false));
  };

  const finish = () => {
    if (isSaving) return;
    // Incomplete examples are dropped so only full trace + reasoning pairs are saved.
    onComplete(
      reviewedCodes.map((c) =>
        isComplete(c)
          ? {
              ...c,
              negativeExampleTrace: (c.negativeExampleTrace ?? '').trim(),
              negativeExampleReasoning: (c.negativeExampleReasoning ?? '').trim(),
            }
          : { ...c, negativeExampleTrace: '', negativeExampleReasoning: '' }
      )
    );
  };

  const suggestion = suggestions[index];
  const isBusy = generating.has(index);
  const showEditor = hasAny(code) || composing.has(index);
  const traceIsReal = realTraces.has(index);
  const traceEditorOpen =
    !traceIsReal && (openTrace.has(index) || !hasText(code.negativeExampleTrace));

  const statusIcon = (c: AxialCode) =>
    isComplete(c) ? (
      <CheckCircle2 size={14} color="var(--green-9)" />
    ) : hasAny(c) ? (
      <CircleDashed size={14} color="var(--amber-9)" />
    ) : (
      <Circle size={14} color="var(--gray-8)" />
    );

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open && mode === 'edit') onCancel?.();
      }}
    >
      <Dialog.Content
        maxWidth="960px"
        style={{ maxHeight: '90vh', overflowY: 'auto' }}
        onEscapeKeyDown={(event) => mode === 'create' && event.preventDefault()}
        onPointerDownOutside={(event) => event.preventDefault()}
      >
        <Flex direction="column" gap="4">
          <Box>
            <Dialog.Title>
              {mode === 'create' ? 'Add examples (optional)' : 'Edit examples'}
            </Dialog.Title>
            <Dialog.Description size="2" color="gray" mt="1">
              Review your axial codes and add a negative example to any of them. You can skip this
              step and come back later.
            </Dialog.Description>
          </Box>

          <Callout.Root size="1" color="blue" variant="soft">
            <Callout.Icon>
              <Info size={16} />
            </Callout.Icon>
            <Callout.Text>
              A negative example is a conversation that looks relevant to a code but does not show
              the behavior. Next to the positive example, it gives the judge a clear boundary and
              reduces false positives on near misses. Examples can be added, changed or removed at
              any time.
            </Callout.Text>
          </Callout.Root>

          <Box>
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
              {progressMessage(percent)} {completeCount} of {reviewedCodes.length} codes complete.
            </Text>
          </Box>

          <Grid columns="240px 1fr" gap="4">
            {/* Code list */}
            <Flex direction="column" gap="1">
              {reviewedCodes.map((c, i) => (
                <Button
                  key={c.axialCodeId ?? `${c.label}-${i}`}
                  type="button"
                  variant={i === index ? 'soft' : 'ghost'}
                  color="gray"
                  onClick={() => setIndex(i)}
                  style={{ justifyContent: 'flex-start' }}
                >
                  {statusIcon(c)}
                  <Text size="2" truncate>
                    {c.label}
                  </Text>
                </Button>
              ))}
            </Flex>

            {/* Editor */}
            <Flex direction="column" gap="3" style={{ minWidth: 0 }}>
              <Flex align="center" gap="2" wrap="wrap">
                <Heading size="4">{code.label}</Heading>
                <Badge
                  color={isComplete(code) ? 'green' : hasAny(code) ? 'amber' : 'gray'}
                  variant="soft"
                >
                  {isComplete(code)
                    ? 'Example added'
                    : hasAny(code)
                      ? 'Incomplete'
                      : 'No negative example'}
                </Badge>
              </Flex>
              <Text size="2" style={{ lineHeight: 1.5 }}>
                {code.description}
              </Text>

              {code.positiveExampleTrace && (
                <Card
                  size="1"
                  style={{
                    background: 'var(--green-2)',
                    border: '1px solid var(--green-6)',
                    borderRadius: 'var(--radius-3)',
                  }}
                >
                  <Flex direction="column" gap="2">
                    <Badge color="green" variant="soft" style={{ alignSelf: 'start' }}>
                      Positive example · demonstrates the behavior
                    </Badge>
                    <AxialCodeExampleConversation trace={code.positiveExampleTrace} />
                  </Flex>
                </Card>
              )}

              {errors[index] && (
                <Text role="alert" color="red" size="2">
                  Could not generate a counterexample: {errors[index]}
                </Text>
              )}

              {isBusy ? (
                <Text role="status" size="2">
                  Creating a counterexample draft…
                </Text>
              ) : suggestion ? (
                <Card
                  size="1"
                  style={{
                    background: 'var(--red-1)',
                    border: '1px dashed var(--red-7)',
                    borderRadius: 'var(--radius-3)',
                  }}
                >
                  <Flex direction="column" gap="3">
                    <Box>
                      <Text size="2" weight="bold" as="div">
                        {suggestion.source === 'real' ? 'Suggested real trace' : 'Generated draft'}
                      </Text>
                      <Text size="1" color="gray">
                        {suggestion.source === 'real'
                          ? 'Is this relevant to the code but missing the behavior? You will be asked to explain why next.'
                          : 'It should be relevant to the code but clearly lack the behavior. You can edit it after accepting.'}
                      </Text>
                    </Box>
                    <AxialCodeExampleConversation trace={suggestion.trace} />
                    <Flex gap="2" justify="end">
                      <Button
                        type="button"
                        variant="soft"
                        color="gray"
                        onClick={() => discardSuggestion(index)}
                      >
                        Discard
                      </Button>
                      <Button type="button" onClick={() => acceptSuggestion(index)}>
                        Use this example
                      </Button>
                    </Flex>
                  </Flex>
                </Card>
              ) : showEditor ? (
                <Card
                  size="1"
                  style={{
                    background: 'var(--red-1)',
                    border: '1px solid var(--red-6)',
                    borderRadius: 'var(--radius-3)',
                  }}
                >
                  <Flex direction="column" gap="3">
                    <Flex justify="between" align="center">
                      <Badge color="red" variant="soft">
                        Negative example · does not show the behavior
                      </Badge>
                      {!traceIsReal && hasText(code.negativeExampleTrace) && (
                        <Button
                          type="button"
                          size="1"
                          variant="soft"
                          color="gray"
                          onClick={() =>
                            setOpenTrace((prev) => withIndex(prev, index, !prev.has(index)))
                          }
                        >
                          {openTrace.has(index) ? 'Hide editor' : 'Edit conversation'}
                        </Button>
                      )}
                    </Flex>

                    {traceEditorOpen && (
                      <Box>
                        <Text as="div" size="2" weight="bold" mb="1">
                          Conversation
                        </Text>
                        <TextArea
                          aria-label="Edit negative example"
                          placeholder={'User: ...\nAssistant: ...'}
                          value={code.negativeExampleTrace ?? ''}
                          onChange={(event) =>
                            updateCode(index, { negativeExampleTrace: event.target.value })
                          }
                          rows={6}
                          maxLength={1100}
                        />
                      </Box>
                    )}
                    {hasText(code.negativeExampleTrace) && (
                      <AxialCodeExampleConversation trace={code.negativeExampleTrace ?? ''} />
                    )}

                    <Box>
                      <Text as="div" size="2" weight="bold" mb="1">
                        Why does this not show the behavior?
                      </Text>
                      <TextArea
                        aria-label="Negative example reasoning"
                        placeholder="Briefly explain what is missing."
                        value={code.negativeExampleReasoning ?? ''}
                        onChange={(event) =>
                          updateCode(index, { negativeExampleReasoning: event.target.value })
                        }
                        rows={3}
                        maxLength={1000}
                      />
                    </Box>

                    <Flex gap="2" justify="end">
                      <Button
                        type="button"
                        size="1"
                        variant="soft"
                        color="gray"
                        onClick={() => void generateSuggestion(index)}
                      >
                        <Sparkles size={12} /> Generate a new draft
                      </Button>
                      <Button
                        type="button"
                        size="1"
                        variant="soft"
                        color="red"
                        onClick={() => removeExample(index)}
                      >
                        Remove example
                      </Button>
                    </Flex>
                  </Flex>
                </Card>
              ) : (
                <Card
                  size="1"
                  style={{ border: '1px dashed var(--gray-7)', borderRadius: 'var(--radius-3)' }}
                >
                  <Flex direction="column" gap="3" align="start">
                    <Text size="2" color="gray">
                      No negative example for this code yet. Add one if you want to sharpen its
                      boundary, or skip it.
                    </Text>
                    <Flex gap="2">
                      <Button
                        type="button"
                        variant="soft"
                        onClick={() => void generateSuggestion(index)}
                      >
                        <Sparkles size={14} /> Generate a draft
                      </Button>
                      <Button
                        type="button"
                        variant="soft"
                        color="gray"
                        onClick={() => setComposing((prev) => withIndex(prev, index, true))}
                      >
                        Write my own
                      </Button>
                    </Flex>
                  </Flex>
                </Card>
              )}
            </Flex>
          </Grid>

          {saveError && (
            <Text role="alert" color="red">
              {saveError}
            </Text>
          )}

          <Flex gap="3" justify="between" align="center">
            <Text size="1" color={incompleteCount > 0 ? 'amber' : 'gray'}>
              {isSaving
                ? 'Saving…'
                : incompleteCount > 0
                  ? `${incompleteCount} incomplete example${incompleteCount > 1 ? 's' : ''} will not be saved.`
                  : ''}
            </Text>
            <Flex gap="2">
              {mode === 'edit' && (
                <Button
                  type="button"
                  variant="soft"
                  color="gray"
                  onClick={onCancel}
                  disabled={isSaving}
                >
                  Cancel
                </Button>
              )}
              <Button type="button" onClick={finish} disabled={isSaving}>
                {mode === 'edit'
                  ? 'Save changes'
                  : completeCount === 0
                    ? 'Continue without examples'
                    : 'Save and continue'}
              </Button>
            </Flex>
          </Flex>
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
