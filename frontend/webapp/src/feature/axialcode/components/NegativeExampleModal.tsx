import { useState } from 'react';
import {
  Badge,
  Box,
  Button,
  Callout,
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

// Matches the backend limit for a stored example trace.
const MAX_TRACE_LENGTH = 1100;

type NegativeDraft = {
  readonly user: string;
  readonly assistant: string;
  readonly reasoning: string;
};

type NegativeProposal = NegativeDraft & {
  // real: existing data, conversation is read-only. generated/own: editable until accepted.
  readonly source: 'real' | 'generated' | 'own';
};

type AcceptedNegative = {
  readonly trace: string;
  readonly reasoning: string;
};

const hasText = (value?: string | null) => Boolean(value?.trim());

function splitTrace(trace: string): { user: string; assistant: string } {
  const match = /^User:\s*([\s\S]*?)\nAssistant:\s*([\s\S]*)$/.exec(trace.trim());
  return match
    ? { user: match[1].trim(), assistant: match[2].trim() }
    : { user: '', assistant: trace.trim() };
}

const joinTrace = (user: string, assistant: string) =>
  `User: ${user.trim()}\nAssistant: ${assistant.trim()}`;

const isDraftComplete = (draft: NegativeDraft) =>
  hasText(draft.user) && hasText(draft.assistant) && hasText(draft.reasoning);

const draftTooLong = (draft: NegativeDraft) =>
  joinTrace(draft.user, draft.assistant).length > MAX_TRACE_LENGTH;

function progressMessage(percent: number) {
  if (percent === 0) return 'Optional, but examples make the judge more accurate.';
  if (percent < 100) return 'Good progress. Complete each example to save it.';
  return 'Both examples are complete and ready to save.';
}

// User, assistant and reasoning each get their own box. Only used for editable proposals.
function NegativeFields({
  draft,
  onChange,
}: {
  readonly draft: NegativeDraft;
  readonly onChange: (draft: NegativeDraft) => void;
}) {
  const over = joinTrace(draft.user, draft.assistant).length - MAX_TRACE_LENGTH;
  return (
    <Flex direction="column" gap="3">
      <Box>
        <Text as="div" size="2" weight="bold" mb="1">
          User
        </Text>
        <TextArea
          aria-label="Negative example user message"
          placeholder="What the user asked."
          value={draft.user}
          onChange={(event) => onChange({ ...draft, user: event.target.value })}
          rows={3}
        />
      </Box>
      <Box>
        <Text as="div" size="2" weight="bold" mb="1">
          Assistant
        </Text>
        <TextArea
          aria-label="Negative example assistant message"
          placeholder="How the assistant responded, without the behavior."
          value={draft.assistant}
          onChange={(event) => onChange({ ...draft, assistant: event.target.value })}
          rows={4}
        />
      </Box>
      <ReasoningField draft={draft} onChange={onChange} />
      {over > 0 && (
        <Text size="1" color="red">
          The conversation is {over} characters too long. Shorten the user or assistant text.
        </Text>
      )}
    </Flex>
  );
}

function ReasoningField({
  draft,
  onChange,
}: {
  readonly draft: NegativeDraft;
  readonly onChange: (draft: NegativeDraft) => void;
}) {
  return (
    <Box>
      <Text as="div" size="2" weight="bold" mb="1">
        Why does this not show the behavior?
      </Text>
      <TextArea
        aria-label="Negative example reasoning"
        placeholder="Briefly explain what is missing. Required to accept."
        value={draft.reasoning}
        onChange={(event) => onChange({ ...draft, reasoning: event.target.value })}
        rows={3}
        maxLength={1000}
      />
    </Box>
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
  // Positive example: an excerpt from a trace of this code (conversation is read-only).
  const [positiveTrace, setPositiveTrace] = useState(code.positiveExampleTrace ?? '');
  const [positiveReasoning, setPositiveReasoning] = useState(code.positiveExampleReasoning ?? '');

  // Negative example: an accepted example is locked. A proposal is reviewed before it replaces it.
  const [accepted, setAccepted] = useState<AcceptedNegative | null>(
    hasText(code.negativeExampleTrace) && hasText(code.negativeExampleReasoning)
      ? {
          trace: code.negativeExampleTrace ?? '',
          reasoning: code.negativeExampleReasoning ?? '',
        }
      : null
  );
  const [proposal, setProposal] = useState<NegativeProposal | null>(null);

  const [searched, setSearched] = useState(false);
  const [isFinding, setIsFinding] = useState(false);
  const [isGenerating, setIsGenerating] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const positiveComplete = hasText(positiveTrace) && hasText(positiveReasoning);
  const positivePartial =
    (hasText(positiveTrace) || hasText(positiveReasoning)) && !positiveComplete;

  const filled = [
    hasText(positiveTrace),
    hasText(positiveReasoning),
    accepted !== null,
    accepted !== null,
  ].filter(Boolean).length;
  const percent = filled * 25;

  const hasSaved = hasText(code.positiveExampleTrace) || hasText(code.negativeExampleTrace);
  const started = searched || filled > 0 || proposal !== null;
  const busy = isFinding || isGenerating || isSaving;
  const canSave =
    (positiveComplete || accepted !== null || hasSaved) &&
    !positivePartial &&
    proposal === null &&
    !busy;
  const canAccept = proposal !== null && isDraftComplete(proposal) && !draftTooLong(proposal);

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
      // A found trace is existing data: it cannot be edited, and the reasoning starts empty.
      if (found.negative) {
        setProposal({ source: 'real', ...splitTrace(found.negative.trace), reasoning: '' });
      }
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
      setProposal({
        source: 'generated',
        ...splitTrace(generated.trace),
        reasoning: generated.reasoning,
      });
      setSearched(true);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setIsGenerating(false);
    }
  };

  const writeOwnNegative = () => {
    setProposal({ source: 'own', user: '', assistant: '', reasoning: '' });
    setSearched(true);
  };

  const acceptProposal = () => {
    if (!proposal || !canAccept) return;
    setAccepted({
      trace: joinTrace(proposal.user, proposal.assistant),
      reasoning: proposal.reasoning.trim(),
    });
    setProposal(null);
  };

  const removeNegative = () => {
    setAccepted(null);
    setProposal(null);
  };

  const save = () => {
    if (!canSave) return;
    onSave({
      positive: positiveComplete
        ? { trace: positiveTrace.trim(), reasoning: positiveReasoning.trim() }
        : null,
      negative: accepted,
    });
  };

  const generateButton = (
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
        : accepted || proposal
          ? 'Generate a draft instead'
          : 'Generate a draft'}
    </Button>
  );

  const negativeHint = proposal
    ? proposal.source === 'real'
      ? 'A real trace from your data. It cannot be edited. Explain why it does not show the behavior, then accept it.'
      : proposal.source === 'generated'
        ? 'A generated draft. Edit it if needed, then accept it. After accepting it can no longer be edited.'
        : 'Write a conversation that looks related but lacks the behavior, then accept it. After accepting it can no longer be edited.'
    : accepted
      ? 'Accepted. To change it, remove it and add a new one.'
      : 'A conversation that looks related to this code but does not show its behavior.';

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

          <Box
            p="3"
            style={{
              background: 'var(--blue-2)',
              border: '1px solid var(--blue-6)',
              borderRadius: 'var(--radius-3)',
              height: '100%',
            }}
          >
            <Callout.Root size="1" color="blue" variant="soft">
              <Callout.Icon>
                <Info size={16} />
              </Callout.Icon>
              <Callout.Text>
                <Flex direction="column" gap="2">
                  <Text as="div" size="2" weight="bold">
                    Examples make the judge more accurate
                  </Text>
                  <Text as="div" size="2">
                    The judge uses this axial code to decide whether a trace shows its behavior.
                    Examples show it exactly what you mean, so it makes fewer mistakes and gives
                    more consistent results.
                  </Text>
                  <Flex direction="column" gap="1">
                    <Text as="div" size="2">
                      <Badge color="green" variant="soft" mr="2">
                        Positive example
                      </Badge>
                      A conversation that <Text weight="bold">shows</Text> the behavior of this
                      axial code.
                    </Text>
                    <Text as="div" size="2">
                      <Badge color="red" variant="soft" mr="2">
                        Negative example
                      </Badge>
                      A conversation that looks related but does <Text weight="bold">not</Text> show
                      the behavior. It helps the judge avoid counting near misses.
                    </Text>
                  </Flex>
                  <Text as="div" size="2" weight="medium" style={{ color: 'var(--gray-12)' }}>
                    Adding examples is optional, but codes with both examples give the judge the
                    clearest picture. You can change or remove them later.
                  </Text>
                </Flex>
              </Callout.Text>
            </Callout.Root>
          </Box>

          {!started ? (
            <Box
              p="3"
              style={{ border: '1px dashed var(--gray-7)', borderRadius: 'var(--radius-3)' }}
            >
              <Flex direction="column" gap="3" align="start">
                <Box>
                  <Text as="div" size="3" weight="bold">
                    Start from your own data
                  </Text>
                  <Text as="p" size="2" color="gray" mt="1" style={{ maxWidth: 620 }}>
                    We take an excerpt from one of this code&apos;s traces as the positive example,
                    and look for a related trace elsewhere as a suggested negative example. You
                    review the negative example and accept or reject it before anything is saved.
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
                    onClick={writeOwnNegative}
                  >
                    Write a negative example myself
                  </Button>
                </Flex>
              </Flex>
            </Box>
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

              <Grid columns={{ initial: '1', md: '2' }} gap="3">
                {/* Positive example */}
                <Box
                  p="3"
                  style={{
                    background: 'var(--green-2)',
                    border: '1px solid var(--green-6)',
                    borderRadius: 'var(--radius-3)',
                    height: '100%',
                  }}
                >
                  <Flex direction="column" gap="3">
                    <Box>
                      <Badge color="green" variant="soft">
                        Positive example · shows the behavior
                      </Badge>
                      <Text as="p" size="1" color="gray" mt="1">
                        An excerpt from one of this code&apos;s own traces. It cannot be edited.
                      </Text>
                    </Box>

                    {hasText(positiveTrace) ? (
                      <AxialCodeExampleConversation trace={positiveTrace} />
                    ) : (
                      <Text size="2" color="gray">
                        No trace excerpt yet. Use “Find new examples” to pick one from this code.
                      </Text>
                    )}

                    {hasText(positiveTrace) && (
                      <Box>
                        <Text as="div" size="2" weight="bold" mb="1">
                          Open code for this trace
                        </Text>
                        <TextArea
                          aria-label="Open code for this trace"
                          placeholder="The open code that was written for this trace."
                          value={positiveReasoning}
                          onChange={(event) => setPositiveReasoning(event.target.value)}
                          rows={3}
                          maxLength={1000}
                        />
                      </Box>
                    )}
                  </Flex>
                </Box>

                {/* Negative example */}
                <Box
                  p="3"
                  style={{
                    background: 'var(--red-2)',
                    border: '1px solid var(--red-6)',
                    borderRadius: 'var(--radius-3)',
                    height: '100%',
                  }}
                >
                  <Flex direction="column" gap="3">
                    <Box>
                      <Badge color="red" variant="soft">
                        Negative example · does not show the behavior
                      </Badge>
                      <Text as="p" size="1" color="gray" mt="1">
                        {negativeHint}
                      </Text>
                    </Box>

                    {proposal ? (
                      <>
                        {proposal.source === 'real' ? (
                          <>
                            <AxialCodeExampleConversation
                              trace={joinTrace(proposal.user, proposal.assistant)}
                            />
                            <ReasoningField
                              draft={proposal}
                              onChange={(d) => setProposal({ ...proposal, ...d })}
                            />
                          </>
                        ) : (
                          <NegativeFields
                            draft={proposal}
                            onChange={(d) => setProposal({ ...proposal, ...d })}
                          />
                        )}
                        <Flex gap="2" wrap="wrap">
                          <Button
                            type="button"
                            size="1"
                            disabled={!canAccept || busy}
                            onClick={acceptProposal}
                          >
                            Accept example
                          </Button>
                          <Button
                            type="button"
                            size="1"
                            variant="soft"
                            color="gray"
                            disabled={busy}
                            onClick={() => setProposal(null)}
                          >
                            Reject
                          </Button>
                          {generateButton}
                        </Flex>
                      </>
                    ) : accepted ? (
                      <>
                        <AxialCodeExampleConversation trace={accepted.trace} />
                        <Box>
                          <Text as="div" size="2" weight="bold" mb="1">
                            Why does this not show the behavior?
                          </Text>
                          <Text as="p" size="2">
                            {accepted.reasoning}
                          </Text>
                        </Box>
                        <Flex gap="2" wrap="wrap">
                          {generateButton}
                          <Button
                            type="button"
                            size="1"
                            variant="soft"
                            color="red"
                            disabled={busy}
                            onClick={removeNegative}
                          >
                            Remove negative example
                          </Button>
                        </Flex>
                      </>
                    ) : (
                      <>
                        <Text size="2" color="gray">
                          No negative example yet. Use “Find new examples” for a suggestion from
                          your data, generate a draft, or write your own.
                        </Text>
                        <Flex gap="2" wrap="wrap">
                          {generateButton}
                          <Button
                            type="button"
                            size="1"
                            variant="soft"
                            color="gray"
                            disabled={busy}
                            onClick={writeOwnNegative}
                          >
                            Write my own
                          </Button>
                        </Flex>
                      </>
                    )}
                  </Flex>
                </Box>
              </Grid>
            </>
          )}

          {error && (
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
              {proposal ? (
                <Text size="1" color="amber">
                  Accept or reject the negative example to save.
                </Text>
              ) : (
                positivePartial && (
                  <Text size="1" color="amber">
                    Fill in the open code to save the positive example.
                  </Text>
                )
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
