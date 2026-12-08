import { useMemo, useState } from 'react';
import { Badge, Blockquote, Box, Button, Flex, Tabs, Text } from '@radix-ui/themes';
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

/** The backend stores examples as "User: ...\nAssistant: ...". */
function splitTrace(trace: string): { user: string; assistant: string } {
  const match = /^User:\s*([\s\S]*?)\nAssistant:\s*([\s\S]*)$/.exec(trace);
  return match ? { user: match[1], assistant: match[2] } : { user: '', assistant: trace };
}

function Bubble({ role, text }: { readonly role: string; readonly text: string }) {
  return (
    <Box p="2" style={{ background: 'var(--gray-2)', borderRadius: 'var(--radius-2)' }}>
      <Text size="1" weight="bold" as="div" mb="1">
        {role}
      </Text>
      <Box className={styles.exampleMarkdown}>
        <ReactMarkdown
          remarkPlugins={[remarkGfm, remarkBreaks]}
          components={{
            p: ({ children }) => (
              <Text as="p" size="2" mb="2">
                {children}
              </Text>
            ),
            strong: ({ children }) => <Text weight="bold">{children}</Text>,
            ul: ({ children }) => (
              <Box asChild>
                <ul>{children}</ul>
              </Box>
            ),
            ol: ({ children }) => (
              <Box asChild>
                <ol>{children}</ol>
              </Box>
            ),
            li: ({ children }) => (
              <li>
                <Text size="2">{children}</Text>
              </li>
            ),
          }}
        >
          {text}
        </ReactMarkdown>
      </Box>
    </Box>
  );
}

function ExampleView({
  example,
  kind,
}: {
  readonly example: AxialCodeSnapshotExample;
  readonly kind: 'positive' | 'negative';
}) {
  const { user, assistant } = splitTrace(example.trace);
  const accent = kind === 'positive' ? 'var(--green-9)' : 'var(--red-9)';

  return (
    <Flex
      direction="column"
      gap="2"
      pl="3"
      style={{ borderLeft: `3px solid ${accent}` }}
      data-testid={`axial-code-${kind}-example`}
    >
      <Text size="1" weight="bold" color={kind === 'positive' ? 'green' : 'red'}>
        {kind === 'positive' ? 'Positive example' : 'Negative example'}
      </Text>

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
  const hasExamples = Boolean(positiveExample || negativeExample);

  return (
    <Flex direction="column" gap="3">
      {positiveExample && <ExampleView example={positiveExample} kind="positive" />}

      {negativeExample && <ExampleView example={negativeExample} kind="negative" />}

      {canEdit && (
        <Box>
          {negativeExample ? (
            <Button size="1" variant="soft" onClick={() => examples.openEditor(snap, code.name)}>
              <Pencil size={12} aria-hidden />
              Edit examples
            </Button>
          ) : (
            <Flex
              direction="column"
              gap="2"
              align="start"
              p="3"
              data-testid="axial-code-examples-empty"
              style={{
                border: '1px dashed var(--gray-7)',
                borderRadius: 'var(--radius-2)',
              }}
            >
              <Text size="2" weight="bold">
                Examples should be added
              </Text>

              <Text size="2" color="gray">
                Adding examples helps the judge understand which traces fit this code and which do
                not.
              </Text>

              <Button size="1" onClick={() => examples.openEditor(snap, code.name)}>
                <Plus size={12} aria-hidden />
                {hasExamples ? 'Add negative example' : 'Add examples'}
              </Button>
            </Flex>
          )}
        </Box>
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
