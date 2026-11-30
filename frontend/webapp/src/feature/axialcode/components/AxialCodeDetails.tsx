import { useMemo, useState } from 'react';
import {
  Badge,
  Blockquote,
  Box,
  Button,
  Flex,
  SegmentedControl,
  Tabs,
  Text,
} from '@radix-ui/themes';
import { ChevronDown, ChevronUp, Pencil, Plus, X } from 'lucide-react';
import type {
  AxialCodeSnapshotCode,
  AxialCodeSnapshotExample,
  AxialCodeSnapshotJustification,
} from '../../../shared/types/axialCodeSnapshotCode.ts';
import styles from '../components/AxialCodeCard/AxialCodeCard.module.css';
import AxialCodeExampleConversation from './AxialCodeExampleConversation.tsx';
import { useAxialCodeExamples } from './AxialCodeExamplesContext.ts';

const VISIBLE_OPEN_CODES = 4;

// ---------- Open codes ----------

interface OpenCodeGroup {
  readonly quote: string;
  readonly reasons: readonly string[];
}

/** The model often cites the same quote for several open codes; show it once with a count. */
function groupJustifications(
  justifications: readonly AxialCodeSnapshotJustification[]
): OpenCodeGroup[] {
  const groups = new Map<string, string[]>();
  for (const j of justifications) {
    const key = j.quote.trim();
    groups.set(key, [...(groups.get(key) ?? []), j.justification]);
  }
  return [...groups].map(([quote, reasons]) => ({ quote, reasons }));
}

function OpenCodeRow({ group }: { readonly group: OpenCodeGroup }) {
  const [showWhy, setShowWhy] = useState(false);
  const Chevron = showWhy ? ChevronUp : ChevronDown;
  return (
    <Flex direction="column" gap="1" data-testid="axial-code-justification">
      <Flex gap="2" align="start">
        <Blockquote size="2" style={{ flex: 1 }}>
          “{group.quote}”
        </Blockquote>
        {group.reasons.length > 1 && (
          <Badge size="1" variant="soft">
            <X size={10} aria-hidden />
            <Text size="1" weight="bold">
              {group.reasons.length}
            </Text>
          </Badge>
        )}
      </Flex>
      <Box>
        <Button
          size="1"
          variant="ghost"
          aria-expanded={showWhy}
          onClick={() => setShowWhy((v) => !v)}
          style={{ fontWeight: 700 }}
        >
          {showWhy ? 'Hide reasoning' : 'Why does this belong?'}
          <Chevron size={14} aria-hidden />
        </Button>
      </Box>
      {showWhy && (
        <Flex direction="column" gap="1" pl="3">
          {group.reasons.map((reason, i) => (
            <Text key={i} as="p" size="1">
              {reason}
            </Text>
          ))}
        </Flex>
      )}
    </Flex>
  );
}

function OpenCodeList({ code }: { readonly code: AxialCodeSnapshotCode }) {
  const [showAll, setShowAll] = useState(false);
  const groups = useMemo(
    () => groupJustifications(code.justifications ?? []),
    [code.justifications]
  );

  // Older results have no justifications; fall back to the plain open code badges.
  if (groups.length === 0) {
    return (
      <Flex wrap="wrap" gap="1">
        {code.sampleOpenCodes.map((c, index) => (
          <Badge key={`${c}-${index}`} variant="surface" size="1">
            {c}
          </Badge>
        ))}
      </Flex>
    );
  }

  const visible = showAll ? groups : groups.slice(0, VISIBLE_OPEN_CODES);
  const hidden = groups.length - visible.length;

  return (
    <Flex direction="column" gap="3">
      {visible.map((group) => (
        <OpenCodeRow key={group.quote} group={group} />
      ))}
      {(hidden > 0 || showAll) && groups.length > VISIBLE_OPEN_CODES && (
        <Box>
          <Button
            size="1"
            variant="soft"
            onClick={() => setShowAll((v) => !v)}
            style={{ fontWeight: 700 }}
          >
            {showAll ? 'Show fewer' : `Show ${hidden} more`}
            {showAll ? <ChevronUp size={14} aria-hidden /> : <ChevronDown size={14} aria-hidden />}
          </Button>
        </Box>
      )}
    </Flex>
  );
}

// ---------- Examples ----------

function ExampleView({
  example,
  kind,
}: {
  readonly example: AxialCodeSnapshotExample;
  readonly kind: 'positive' | 'negative';
}) {
  const accent = kind === 'positive' ? 'var(--green-9)' : 'var(--red-9)';
  return (
    <Flex
      direction="column"
      gap="2"
      pl="3"
      style={{ borderLeft: `3px solid ${accent}` }}
      data-testid={`axial-code-${kind}-example`}
    >
      <AxialCodeExampleConversation trace={example.trace} />
      {example.reasoning && (
        <Text as="p" size="2">
          {example.reasoning}
        </Text>
      )}
    </Flex>
  );
}

function ExamplesPanel({
  code,
  snap,
}: {
  readonly code: AxialCodeSnapshotCode;
  readonly snap: 'A' | 'B';
}) {
  const examples = useAxialCodeExamples();
  const canEdit = examples !== null;
  const { positiveExample, negativeExample } = code;
  const [kind, setKind] = useState<'positive' | 'negative'>(
    positiveExample ? 'positive' : 'negative'
  );
  const showSwitch = canEdit || Boolean(positiveExample && negativeExample);
  const active = kind === 'positive' ? positiveExample : negativeExample;

  return (
    <Flex direction="column" gap="3">
      {showSwitch && (
        <SegmentedControl.Root
          size="1"
          value={kind}
          onValueChange={(v) => setKind(v as 'positive' | 'negative')}
        >
          <SegmentedControl.Item value="positive">
            <Text weight="bold">Fits this code</Text>
          </SegmentedControl.Item>
          <SegmentedControl.Item value="negative">
            <Text weight="bold">Does not fit</Text>
          </SegmentedControl.Item>
        </SegmentedControl.Root>
      )}

      {active && <ExampleView example={active} kind={kind} />}

      {kind === 'positive' && !positiveExample && (
        <Text size="2" color="gray">
          This code has no positive example.
        </Text>
      )}

      {kind === 'negative' && negativeExample && canEdit && (
        <Box>
          <Button size="1" variant="soft" onClick={() => examples.openEditor(snap, code.name)}>
            <Pencil size={12} aria-hidden />
            Edit negative example
          </Button>
        </Box>
      )}

      {kind === 'negative' && !negativeExample && canEdit && (
        <Flex
          direction="column"
          gap="2"
          align="start"
          p="3"
          data-testid="axial-code-negative-example-empty"
          style={{ border: '1px dashed var(--gray-7)', borderRadius: 'var(--radius-2)' }}
        >
          <Text size="2" weight="bold">
            No negative example yet
          </Text>
          <Text size="2" color="gray">
            A counterexample helps the judge recognise near misses that look like this code but are
            not. It is optional, and you can change it later.
          </Text>
          <Button size="1" onClick={() => examples.openEditor(snap, code.name)}>
            <Plus size={12} aria-hidden />
            Add negative example
          </Button>
        </Flex>
      )}
    </Flex>
  );
}

// ---------- Expanded section ----------

export default function AxialCodeDetails({
  code,
  snap,
}: {
  readonly code: AxialCodeSnapshotCode;
  readonly snap: 'A' | 'B';
}) {
  const canEdit = useAxialCodeExamples() !== null;
  const hasExamples = Boolean(code.positiveExample || code.negativeExample);
  const openCodeTotal = code.justifications?.length ?? code.openCodeCount;

  const overview = (
    <Flex direction="column" gap="3">
      {code.rationale && (
        <Box
          p="3"
          data-testid="axial-code-rationale"
          style={{ background: 'var(--gray-2)', borderRadius: 'var(--radius-2)' }}
        >
          <Text size="1" weight="bold" className={styles.sectionLabel} as="div" mb="1">
            Why this code exists
          </Text>
          <Text as="p" size="2">
            {code.rationale}
          </Text>
        </Box>
      )}
      <Box>
        <Text size="1" weight="bold" className={styles.sectionLabel} as="div" mb="2">
          Open codes ({openCodeTotal})
        </Text>
        <OpenCodeList code={code} />
      </Box>
    </Flex>
  );

  return (
    <Box pt="3" style={{ borderTop: '1px dashed var(--gray-5)' }}>
      {hasExamples || canEdit ? (
        <Tabs.Root defaultValue="overview">
          <Tabs.List size="1">
            <Tabs.Trigger value="overview" style={{ fontWeight: 700 }}>
              Overview
            </Tabs.Trigger>
            <Tabs.Trigger value="examples" style={{ fontWeight: 700 }}>
              Examples
              {canEdit && !code.negativeExample && (
                <Badge size="1" variant="soft" ml="2">
                  Add
                </Badge>
              )}
            </Tabs.Trigger>
          </Tabs.List>
          <Box pt="3">
            <Tabs.Content value="overview">{overview}</Tabs.Content>
            <Tabs.Content value="examples">
              <ExamplesPanel code={code} snap={snap} />
            </Tabs.Content>
          </Box>
        </Tabs.Root>
      ) : (
        overview
      )}
    </Box>
  );
}
