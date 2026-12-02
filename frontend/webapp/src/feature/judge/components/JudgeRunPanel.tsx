import {
  Box,
  Button,
  Callout,
  Checkbox,
  Flex,
  SegmentedControl,
  Spinner,
  Text,
} from '@radix-ui/themes';
import { AlertCircle, Gavel } from 'lucide-react';
import { CONSISTENCY_REPETITIONS, type JudgeTemplate, type RunError } from '../hooks/judgeUtils';
import JudgeTemplateSelect from './JudgeTemplateSelect';
import TraceCollectionSelect from './TraceCollectionSelect';
import { colors } from '../../../shared/styling/colors';
import styles from './JudgeRunPanel.module.css';
import TemplatePreviewList from './TemplatePreviewList';
import RawDataSelect from './RawdataSelect';
import type { RawData } from '../hooks/rawDataUtils';

export type JudgeMode = 'testing' | 'run';

type Props = {
  readonly templates: JudgeTemplate[];
  readonly onTemplateChange: (ids: string[]) => void;
  readonly rawdatas: RawData[];
  readonly onRawDataChange: (ids: string[]) => void;
  readonly mode: JudgeMode;
  readonly onModeChange: (mode: JudgeMode) => void;
  readonly onRun: () => void;
  readonly canRun: boolean;
  readonly loading: boolean;
  readonly error: RunError | null;
  readonly projectId?: string;
  readonly versionId?: string;
  readonly description?: string;
  readonly template?: string;
  readonly onCollectionChange: (ids: string[]) => void;
  readonly selectedTemplates: JudgeTemplate[];
  readonly onEditTemplate: (templateId: string) => void;
  // Judge every item several times to measure consistency (testing mode only).
  readonly checkConsistency: boolean;
  readonly onCheckConsistencyChange: (checked: boolean) => void;
};

export default function RunJudgePanel({
  templates,
  onTemplateChange,
  mode,
  onModeChange,
  onRawDataChange,
  onRun,
  canRun,
  loading,
  error,
  projectId,
  versionId,
  onCollectionChange,
  selectedTemplates,
  onEditTemplate,
  checkConsistency,
  onCheckConsistencyChange,
}: Props) {
  return (
    <Box
      style={{
        background: `var(--${colors.theme.radix.primary}-2)`,
        border: `1px solid var(--${colors.theme.radix.primary}-6)`,
        borderRadius: 'var(--radius-3)',
        padding: '14px 18px',
      }}
    >
      <form
        onSubmit={(e) => {
          e.preventDefault();
          if (canRun) onRun();
        }}
      >
        <Flex direction="column" gap="3">
          <SegmentedControl.Root
            className={styles.modeToggle}
            value={mode}
            onValueChange={(v) => onModeChange(v as JudgeMode)}
            radius="full"
            style={{ alignSelf: 'flex-start' }}
          >
            <SegmentedControl.Item value="run">Evaluate data</SegmentedControl.Item>
            <SegmentedControl.Item value="testing">Test templates</SegmentedControl.Item>
          </SegmentedControl.Root>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr' }}>
            {mode === 'testing' && (
              <div style={{ gridArea: '1 / 1' }}>
                <JudgeTemplateSelect
                  templates={templates}
                  onChange={(updatedIds: string[]) => onTemplateChange(updatedIds)}
                />
              </div>
            ) || (
              <div style={{ gridArea: '1 / 1' }}>
                <RawDataSelect
                  projectId={projectId}
                  versionId={versionId}
                  onChange={onRawDataChange}
                />
              </div>
            )}
            <div style={{ gridArea: '1 / 1', pointerEvents: 'none' }}>
              <TraceCollectionSelect
                projectId={projectId}
                versionId={versionId}
                onChange={onCollectionChange}
              />
            </div>
          </div>

          {mode === 'testing' && selectedTemplates.length > 0 && (
            <TemplatePreviewList templates={selectedTemplates} onEdit={onEditTemplate} />
          )}

          {mode === 'testing' && (
            <Text as="label" size="2">
              <Flex gap="2" align="start">
                <Checkbox
                  checked={checkConsistency}
                  onCheckedChange={(checked) => onCheckConsistencyChange(checked === true)}
                />
                <Box>
                  <Text as="span">Check consistency (judge each trace {CONSISTENCY_REPETITIONS}×)</Text>
                  <Text as="p" size="1" color="gray">
                    Shows whether the judge gives the same verdict every time. Makes{' '}
                    {CONSISTENCY_REPETITIONS}× as many LLM calls.
                  </Text>
                </Box>
              </Flex>
            </Text>
          )}

          {mode === 'run' && (
            <Text size="2" color="gray">
              Judging with all {templates.length} active templates.
            </Text>
          )}

          <Button type="submit" disabled={!canRun}>
            {loading ? <Spinner /> : <Gavel size={16} />}
            {loading ? 'Running judge' : 'Run judge'}
          </Button>

          {error && (
            <Callout.Root color="red" size="1">
              <Callout.Icon>
                <AlertCircle size={16} />
              </Callout.Icon>
              <Callout.Text>{error.message}</Callout.Text>
            </Callout.Root>
          )}
          {error && (
            <Box>
              <pre style={{ margin: 0, overflowX: 'auto', fontSize: 'var(--font-size-1)' }}>
                {error.raw}
              </pre>
            </Box>
          )}
        </Flex>
      </form>
    </Box>
  );
}