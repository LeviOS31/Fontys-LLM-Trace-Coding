import { useState } from 'react';
import {
  Badge,
  Box,
  Button,
  Callout,
  Card,
  Dialog,
  Flex,
  Progress,
  Text,
  TextArea,
} from '@radix-ui/themes';
import { Info, Sparkles } from 'lucide-react';
import { generateNegativeExampleDraft, type NegativeExample } from '../../../shared/api/axialCode';
import type { AxialCode } from '../../../shared/types/axialCode';
import AxialCodeExampleConversation from './AxialCodeExampleConversation';

type Props = {
  readonly projectId: string;
  readonly projectVersionId: string;
  readonly code: AxialCode;
  readonly isSaving: boolean;
  readonly saveError?: string | null;
  /** Called with the example to store, or null to remove the existing one. */
  readonly onSave: (example: NegativeExample | null) => void;
  readonly onClose: () => void;
};

const hasText = (value?: string | null) => Boolean(value?.trim());

function progressMessage(percent: number) {
  if (percent === 0) return 'Optional. An example helps the judge apply this code more precisely.';
  if (percent < 100) return 'Almost there. Fill in the other field to save the example.';
  return 'Complete. This example is ready to save.';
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
  const [trace, setTrace] = useState(code.negativeExampleTrace ?? '');
  const [reasoning, setReasoning] = useState(code.negativeExampleReasoning ?? '');
  const [isGenerating, setIsGenerating] = useState(false);
  const [generationError, setGenerationError] = useState<string | null>(null);

  const hasTrace = hasText(trace);
  const hasReasoning = hasText(reasoning);
  const percent = (Number(hasTrace) + Number(hasReasoning)) * 50;
  const hasSaved = hasText(code.negativeExampleTrace) && hasText(code.negativeExampleReasoning);
  const canSave = hasTrace && hasReasoning && !isSaving && !isGenerating;

  const generateDraft = async () => {
    setGenerationError(null);
    setIsGenerating(true);
    try {
      const generated = await generateNegativeExampleDraft(projectId, projectVersionId, {
        label: code.label,
        description: code.description,
        judgeGuidelines: code.judgeGuidelines ?? '',
        positiveExampleTrace: code.positiveExampleTrace,
      });
      setTrace(generated.trace);
      setReasoning(generated.reasoning);
    } catch (error) {
      setGenerationError(error instanceof Error ? error.message : String(error));
    } finally {
      setIsGenerating(false);
    }
  };

  const save = () => {
    if (!canSave) return;
    onSave({ trace: trace.trim(), reasoning: reasoning.trim() });
  };

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open && !isSaving) onClose();
      }}
    >
      <Dialog.Content maxWidth="720px" style={{ maxHeight: '90vh', overflowY: 'auto' }}>
        <Flex direction="column" gap="4">
          <Box>
            <Dialog.Title>
              {hasSaved ? 'Edit negative example' : 'Add negative example'}
            </Dialog.Title>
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
                Why add a negative example?
              </Text>
              A negative example is a conversation that looks related to this code but does not show
              the behavior. Together with the positive example, it tells the judge where the code
              ends, which reduces false positives on near misses.
              <Text as="span" style={{ display: 'block', marginTop: 8 }}>
                Generated codes start without one. It is optional, and you can change or remove it
                at any time, for example when you notice the judge applying this code too broadly.
              </Text>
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
              {progressMessage(percent)}
            </Text>
          </Box>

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

          <Card
            size="1"
            style={{
              background: 'var(--red-1)',
              border: '1px solid var(--red-6)',
              borderRadius: 'var(--radius-3)',
            }}
          >
            <Flex direction="column" gap="3">
              <Flex justify="between" align="center" gap="2" wrap="wrap">
                <Badge color="red" variant="soft">
                  Negative example · does not show the behavior
                </Badge>
                <Button
                  type="button"
                  size="1"
                  variant="soft"
                  disabled={isGenerating || isSaving}
                  onClick={() => void generateDraft()}
                >
                  <Sparkles size={12} />
                  {isGenerating
                    ? 'Generating…'
                    : hasTrace || hasReasoning
                      ? 'Replace with a new draft'
                      : 'Generate a draft'}
                </Button>
              </Flex>

              {generationError && (
                <Text role="alert" color="red" size="2">
                  Could not generate a draft: {generationError}
                </Text>
              )}

              <Box>
                <Text as="div" size="2" weight="bold" mb="1">
                  Conversation
                </Text>
                <TextArea
                  aria-label="Negative example conversation"
                  placeholder={'User: ...\nAssistant: ...'}
                  value={trace}
                  onChange={(event) => setTrace(event.target.value)}
                  rows={6}
                  maxLength={1100}
                />
                <Text as="p" size="1" color="gray" mt="1">
                  Start with “User:” followed by “Assistant:” so the conversation displays
                  correctly.
                </Text>
              </Box>

              {hasTrace && (
                <Box>
                  <Text as="div" size="1" weight="bold" color="gray" mb="1">
                    Preview
                  </Text>
                  <AxialCodeExampleConversation trace={trace} />
                </Box>
              )}

              <Box>
                <Text as="div" size="2" weight="bold" mb="1">
                  Why does this not show the behavior?
                </Text>
                <TextArea
                  aria-label="Negative example reasoning"
                  placeholder="Briefly explain what is missing."
                  value={reasoning}
                  onChange={(event) => setReasoning(event.target.value)}
                  rows={3}
                  maxLength={1000}
                />
              </Box>
            </Flex>
          </Card>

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
                  disabled={isSaving}
                  onClick={() => onSave(null)}
                >
                  Remove example
                </Button>
              )}
            </Box>
            <Flex gap="3" align="center">
              {hasTrace !== hasReasoning && (
                <Text size="1" color="amber">
                  Fill in both fields to save.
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
                {isSaving ? 'Saving…' : 'Save example'}
              </Button>
            </Flex>
          </Flex>
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
