import { useEffect, useState } from 'react';
import {
  Box,
  Button,
  Callout,
  Dialog,
  Flex,
  ScrollArea,
  Spinner,
  Text,
  TextArea,
} from '@radix-ui/themes';
import { AlertCircle, Sparkles } from 'lucide-react';
import {
  improveJudgeTemplateFromFeedback,
  type JudgeTemplateImprovementDraft,
} from '../../../shared/api/judgeFeedback';
import { useUpdateJudgeTemplate } from '../../judgeTemplate/hooks/useUpdateJudgeTemplate';

type Props = {
  readonly projectId: string;
  readonly versionId: string;
  readonly judgeCollectionId: string;
  readonly judgeRunId: string;
  readonly judgeTemplateId: string;
  readonly onClose: () => void;
  readonly onRunImprovedTemplate: () => void;
  readonly canRunImprovedTemplate: boolean;
};

type TemplateChange = {
  kind: 'context' | 'addition' | 'deletion';
  text: string;
};

function getTemplateChanges(original: string, updated: string): TemplateChange[] {
  const toLines = (content: string) => {
    if (content.length === 0) return [];
    const lines = content.split(/\r?\n/);
    if (lines[lines.length - 1] === '') lines.pop();
    return lines;
  };
  const originalLines = toLines(original);
  const updatedLines = toLines(updated);
  const lengths = Array.from({ length: originalLines.length + 1 }, () =>
    new Array<number>(updatedLines.length + 1).fill(0)
  );

  for (let originalIndex = originalLines.length - 1; originalIndex >= 0; originalIndex -= 1) {
    for (let updatedIndex = updatedLines.length - 1; updatedIndex >= 0; updatedIndex -= 1) {
      lengths[originalIndex][updatedIndex] =
        originalLines[originalIndex] === updatedLines[updatedIndex]
          ? lengths[originalIndex + 1][updatedIndex + 1] + 1
          : Math.max(
              lengths[originalIndex + 1][updatedIndex],
              lengths[originalIndex][updatedIndex + 1]
            );
    }
  }

  const changes: TemplateChange[] = [];
  let originalIndex = 0;
  let updatedIndex = 0;
  while (originalIndex < originalLines.length || updatedIndex < updatedLines.length) {
    if (
      originalIndex < originalLines.length &&
      updatedIndex < updatedLines.length &&
      originalLines[originalIndex] === updatedLines[updatedIndex]
    ) {
      changes.push({ kind: 'context', text: originalLines[originalIndex] });
      originalIndex += 1;
      updatedIndex += 1;
    } else if (
      originalIndex < originalLines.length &&
      (updatedIndex >= updatedLines.length ||
        lengths[originalIndex + 1][updatedIndex] >= lengths[originalIndex][updatedIndex + 1])
    ) {
      changes.push({ kind: 'deletion', text: originalLines[originalIndex] });
      originalIndex += 1;
    } else {
      changes.push({ kind: 'addition', text: updatedLines[updatedIndex] });
      updatedIndex += 1;
    }
  }
  return changes;
}

export default function ImproveJudgeTemplateModal({
  projectId,
  versionId,
  judgeCollectionId,
  judgeRunId,
  judgeTemplateId,
  onClose,
  onRunImprovedTemplate,
  canRunImprovedTemplate,
}: Props) {
  const [draft, setDraft] = useState<JudgeTemplateImprovementDraft | null>(null);
  const [templateContent, setTemplateContent] = useState('');
  const [generationError, setGenerationError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const { mutate: saveTemplate, isPending: isSaving } = useUpdateJudgeTemplate(
    projectId,
    versionId
  );

  useEffect(() => {
    const controller = new AbortController();
    void improveJudgeTemplateFromFeedback(
      { projectId, versionId, judgeCollectionId, judgeRunId },
      judgeTemplateId,
      controller.signal
    )
      .then((result) => {
        setDraft(result);
        setTemplateContent(result.proposedTemplateContent);
      })
      .catch((error: unknown) => {
        if (controller.signal.aborted) return;
        setGenerationError(
          error instanceof Error ? error.message : 'Could not generate template improvements.'
        );
      });

    return () => controller.abort();
  }, [judgeCollectionId, judgeRunId, judgeTemplateId, projectId, versionId]);

  const acceptChanges = (runAfterSave = false) => {
    if (!draft || isSaving) return;
    setSaveError(null);
    saveTemplate(
      { judgeTemplateId, content: templateContent },
      {
        onSuccess: () => {
          onClose();
          if (runAfterSave) onRunImprovedTemplate();
        },
        onError: (error) => {
          setSaveError(error instanceof Error ? error.message : 'Could not save the template.');
        },
      }
    );
  };

  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open && !isSaving) onClose();
      }}
    >
      <Dialog.Content maxWidth="760px">
        <Flex align="center" gap="2" mb="2">
          <Sparkles size={18} />
          <Dialog.Title mb="0">Improve the Judge</Dialog.Title>
        </Flex>
        <Dialog.Description size="2" color="gray" mb="4">
          This summary is based on saved evaluations from this run. The proposed template keeps your
          existing prompt and adds guideline bullets. Accepting saves a new template version. Accept
          and run also reruns these inputs and appends a separate run to this template&apos;s
          collection; existing runs remain available.
        </Dialog.Description>

        {generationError ? (
          <Callout.Root color="red" role="alert" mb="4">
            <Callout.Icon>
              <AlertCircle size={16} />
            </Callout.Icon>
            <Callout.Text>{generationError}</Callout.Text>
          </Callout.Root>
        ) : !draft ? (
          <Flex align="center" gap="2" py="6">
            <Spinner />
            <Text>Gathering feedback and generating proposed guidelines…</Text>
          </Flex>
        ) : (
          <Flex direction="column" gap="4">
            <label>
              <Text as="div" size="2" weight="medium" mb="1">
                Guideline summary
              </Text>
              <TextArea
                aria-label="Guideline summary"
                value={draft.guidelineSummary}
                readOnly
                rows={4}
                style={{ resize: 'vertical' }}
              />
            </label>

            <Box
              role="region"
              aria-label="Proposed template changes"
              p="3"
              style={{
                border: '1px solid var(--gray-6)',
                borderRadius: 'var(--radius-3)',
              }}
            >
              <Flex align="center" justify="between" gap="2" mb="2">
                <Text size="2" weight="medium">
                  Proposed template changes
                </Text>
                <Flex gap="3" aria-label="Diff legend">
                  <Text size="1" color="green">
                    + Added
                  </Text>
                  <Text size="1" color="red">
                    - Removed
                  </Text>
                </Flex>
              </Flex>
              <ScrollArea
                type="hover"
                scrollbars="vertical"
                style={{ height: '220px', minHeight: 0 }}
              >
                <Box p="2">
                  <pre
                    style={{
                      margin: 0,
                      fontFamily: 'var(--code-font-family)',
                      fontSize: 12.5,
                      lineHeight: 1.6,
                      whiteSpace: 'pre-wrap',
                      overflowWrap: 'anywhere',
                    }}
                  >
                    {getTemplateChanges(draft.originalTemplateContent, templateContent).map(
                      ({ kind, text }, index, changes) => {
                        const lineStyle =
                          kind === 'addition'
                            ? {
                                color: 'var(--green-11)',
                                backgroundColor: 'var(--green-3)',
                                boxShadow: '0 0 0 2px var(--green-3)',
                              }
                            : kind === 'deletion'
                              ? {
                                  color: 'var(--red-11)',
                                  backgroundColor: 'var(--red-3)',
                                  boxShadow: '0 0 0 2px var(--red-3)',
                                }
                              : undefined;
                        return (
                          <span key={`${kind}-${index}-${text}`} style={lineStyle}>
                            {kind === 'addition' ? '+ ' : kind === 'deletion' ? '- ' : '  '}
                            {text}
                            {index < changes.length - 1 ? '\n' : ''}
                          </span>
                        );
                      }
                    )}
                  </pre>
                </Box>
              </ScrollArea>
            </Box>

            <label>
              <Text as="div" size="2" weight="medium" mb="1">
                Edit proposed Judge Template
              </Text>
              <TextArea
                aria-label="Proposed Judge Template"
                value={templateContent}
                onChange={(event) => setTemplateContent(event.target.value)}
                rows={15}
                style={{
                  resize: 'vertical',
                  fontFamily: 'var(--code-font-family)',
                  fontSize: 12.5,
                  lineHeight: 1.6,
                }}
              />
            </label>
          </Flex>
        )}

        {saveError && (
          <Callout.Root color="red" role="alert" mt="3">
            <Callout.Icon>
              <AlertCircle size={16} />
            </Callout.Icon>
            <Callout.Text>{saveError}</Callout.Text>
          </Callout.Root>
        )}

        <Flex justify="end" gap="2" mt="5">
          <Button type="button" variant="soft" color="gray" onClick={onClose} disabled={isSaving}>
            Cancel
          </Button>
          <Button
            type="button"
            onClick={() => acceptChanges()}
            disabled={!draft || !templateContent.trim() || isSaving}
          >
            {isSaving && <Spinner />}
            Accept changes
          </Button>
          <Button
            type="button"
            onClick={() => acceptChanges(true)}
            disabled={!draft || !templateContent.trim() || isSaving || !canRunImprovedTemplate}
          >
            {isSaving && <Spinner />}
            Accept and run
          </Button>
        </Flex>
      </Dialog.Content>
    </Dialog.Root>
  );
}
