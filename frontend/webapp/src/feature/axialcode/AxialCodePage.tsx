import { useState, useMemo } from 'react';
import { Box, Flex, Grid, Heading, Text } from '@radix-ui/themes';
import { useQueryClient } from '@tanstack/react-query';
import type {
  AxialCodeExamplesUpdate,
  AxialCodeNegativeExampleUpdate,
  CurrentAxialCodesResponse,
} from '../../shared/api/axialCode.ts';
import { QUERY_KEYS } from '../../shared/api/queryKeys.ts';
import { LayoutDashboard } from 'lucide-react';
import { Navigate, useParams, useSearchParams } from 'react-router';
import type { AxialCode as ApiAxialCode } from '../../shared/types/axialCode.ts';
import type { Snapshot } from '../../shared/types/snapshot.ts';
import { GenerateAxialCodesPanel } from './components/GenerateAxailCodesPanal/GenerateAxialCodesPanel.tsx';
import InterpretationPanel from './components/InterpretationPanel/InterpretationPanel.tsx';
import { useGetCurrentAxialCodesOfVersion } from './hooks/useGetCurrentAxialCodesOfVersion.ts';
import { useGetOpenCodesByVersion } from './hooks/useGetOpenCodesByVersion.ts';
import { useSaveAxialCodingResults } from './hooks/useSaveAxialCodingResults.ts';
import { useUpdateAxialCodeExamples } from './hooks/useUpdateAxialCodeExamples.ts';
import SnapshotSummaryCard from './components/SnapshotSummaryCard.tsx';
import AxialCodeList from './components/AxialCodeList.tsx';
import { convertApiCodesToSnapshot } from '../../shared/util/convertApiCodesToSnapshot.ts';
import { compareAxialCodes } from '../../shared/util/compareAxialCodes.ts';
import buildComparisonColors from '../../shared/util/buildComparisonColors.ts';
import ChangesSection from './components/ChangesSection/ChangesSection.tsx';
import NegativeExampleModal from './components/NegativeExampleModal.tsx';
import { AxialCodeExamplesProvider } from './components/AxialCodeExamplesContext.ts';
import OutputSafetyNotice from '../../components/OutputSafetyNotice.tsx';
import type { OutputSafetyReview } from '../../shared/types/outputSafety.ts';
import './AxialCodePage.module.css';

function formatDate(iso: string): string {
  return new Date(iso).toLocaleString('en-US', {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

// Only complete examples (trace + reasoning) are sent. Codes without one are left out.
function getNegativeExampleUpdates(axialCodes: ApiAxialCode[]): AxialCodeNegativeExampleUpdate[] {
  return axialCodes.flatMap((code) => {
    const trace = code.negativeExampleTrace?.trim();
    const reasoning = code.negativeExampleReasoning?.trim();
    return code.axialCodeId && trace && reasoning
      ? [{ axialCodeId: code.axialCodeId, trace, reasoning }]
      : [];
  });
}

// Freshly generated codes carry no approved example; users add one later per code.
function withoutNegativeExample(code: ApiAxialCode): ApiAxialCode {
  return { ...code, negativeExampleTrace: '', negativeExampleReasoning: '' };
}

type PageParams = {
  id: string;
  versionId: string;
};

type ExampleEditorTarget = {
  snap: 'A' | 'B';
  name: string;
};

function SectionHead({ title, subtitle }: { readonly title: string; readonly subtitle?: string }) {
  return (
    <Box mb="3">
      <Heading size="3" style={{ letterSpacing: '-0.01em' }}>
        {title}
      </Heading>
      {subtitle && (
        <Text as="p" size="2" color="gray" mt="1" style={{ maxWidth: 600 }}>
          {subtitle}
        </Text>
      )}
    </Box>
  );
}

export default function AxialCodePage() {
  const { id: projectId, versionId } = useParams<PageParams>();
  const [searchParams] = useSearchParams();
  // Set when we arrive from a chart click: this code starts expanded.
  const expandedCodeName = searchParams.get('code') ?? undefined;

  const [draftAxialCodes, setDraftAxialCodes] = useState<ApiAxialCode[] | null>(null);
  const [draftAxialCodingResultId, setDraftAxialCodingResultId] = useState<string | null>(null);
  const [snapshotAGeneratedAt, setSnapshotAGeneratedAt] = useState<string>('');
  const [snapshotBGeneratedAt, setSnapshotBGeneratedAt] = useState<string>('');
  const [lastFeedback, setLastFeedback] = useState<string | null>(null);
  const [safetyReview, setSafetyReview] = useState<OutputSafetyReview | null>(null);
  const [reviewError, setReviewError] = useState<string | null>(null);
  const [editing, setEditing] = useState<ExampleEditorTarget | null>(null);
  const [exampleError, setExampleError] = useState<string | null>(null);

  const queryClient = useQueryClient();

  const isReady = Boolean(projectId && versionId);

  const { data: savedAxialCodes } = useGetCurrentAxialCodesOfVersion(
    projectId ?? '',
    versionId ?? '',
    isReady
  );
  const { data: openCodes } = useGetOpenCodesByVersion(projectId ?? '', versionId ?? '');
  const { mutate: saveAxialCodes, isPending: isSaving } = useSaveAxialCodingResults(
    projectId ?? '',
    versionId ?? '',
    isReady
  );
  const { mutate: updateExamples, isPending: isUpdatingExample } = useUpdateAxialCodeExamples(
    projectId ?? '',
    versionId ?? ''
  );

  const savedCodes = savedAxialCodes?.axialCodes ?? [];
  const openCodeTextById = useMemo(
    () =>
      Object.fromEntries(
        (openCodes ?? []).map((openCode) => [openCode.traceId, openCode.openCode])
      ),
    [openCodes]
  );

  // What changed between the approved codes (A) and the regenerated draft (B).
  const comparison = useMemo(() => {
    const approvedCodes = savedAxialCodes?.axialCodes ?? [];
    if (!approvedCodes.length || !draftAxialCodes?.length) return null;
    const result = compareAxialCodes(approvedCodes, draftAxialCodes);
    return {
      result,
      colorOf: buildComparisonColors(approvedCodes, result),
      changeOf: new Map(result.changes.map((change) => [change.code, change])),
    };
  }, [savedAxialCodes, draftAxialCodes]);

  const snapshotA = useMemo<Snapshot | null>(() => {
    const codes = savedAxialCodes?.axialCodes ?? [];
    if (!codes.length) return null;
    const apiCreatedAt = savedAxialCodes?.createdAt ? formatDate(savedAxialCodes.createdAt) : '';
    return convertApiCodesToSnapshot(
      codes,
      'Version A',
      snapshotAGeneratedAt || apiCreatedAt || 'Approved',
      openCodeTextById,
      { colorOf: comparison?.colorOf }
    );
  }, [savedAxialCodes, snapshotAGeneratedAt, openCodeTextById, comparison]);

  const snapshotB = useMemo<Snapshot | null>(() => {
    if (!draftAxialCodes?.length) return null;
    return convertApiCodesToSnapshot(
      draftAxialCodes,
      'Version B',
      snapshotBGeneratedAt,
      openCodeTextById,
      comparison ?? undefined
    );
  }, [draftAxialCodes, snapshotBGeneratedAt, openCodeTextById, comparison]);

  if (!projectId || !versionId) return <Navigate to="/404" replace />;

  const handleGenerated = ({
    axialCodingResultId,
    axialCodes,
    feedback,
    safetyReview: generatedSafetyReview,
  }: {
    axialCodingResultId: string;
    axialCodes: ApiAxialCode[];
    feedback?: string | null;
    safetyReview?: OutputSafetyReview;
  }) => {
    setReviewError(null);
    setSafetyReview(
      generatedSafetyReview ?? {
        status: 'unavailable',
        flagged: false,
        concerns: [],
        message: 'Safety review status was not returned. Review generated content manually.',
      }
    );
    const generatedAt = formatDate(new Date().toISOString());

    // First generation: save right away. Examples are added later, per code.
    if (savedCodes.length === 0) {
      const createdAt = new Date().toISOString();

      setLastFeedback(feedback ?? null);
      setSnapshotAGeneratedAt(generatedAt);

      queryClient.setQueryData<CurrentAxialCodesResponse>(
        QUERY_KEYS.axialCoding.currentAxialCodesOfVersion(versionId),
        {
          axialCodes: axialCodes.map(withoutNegativeExample),
          createdAt,
        }
      );

      return;
    }

    // Regeneration: show the result as Version B next to the approved Version A.
    setLastFeedback(feedback ?? null);
    setSnapshotBGeneratedAt(generatedAt);
    setDraftAxialCodes(axialCodes);
    setDraftAxialCodingResultId(axialCodingResultId);
  };

  const handleApproveB = () => {
    if (!draftAxialCodingResultId || !draftAxialCodes) return;
    const timestamp = snapshotBGeneratedAt;
    const negativeExamples = getNegativeExampleUpdates(draftAxialCodes);
    saveAxialCodes(
      { axialCodingResultId: draftAxialCodingResultId, negativeExamples },
      {
        onSuccess: () => {
          setSnapshotAGeneratedAt(timestamp);
          setDraftAxialCodes(null);
          setDraftAxialCodingResultId(null);
          setSnapshotBGeneratedAt('');
          setLastFeedback(null);
          setSafetyReview(null);
          setReviewError(null);
        },
        onError: (error) => setReviewError(error.message),
      }
    );
  };

  const handleDiscardB = () => {
    setDraftAxialCodes(null);
    setDraftAxialCodingResultId(null);
    setSnapshotBGeneratedAt('');
    setLastFeedback(null);
    setSafetyReview(null);
    setReviewError(null);
  };

  // ----- Per-code example editing -----

  const openEditor = (snap: 'A' | 'B', name: string) => {
    setExampleError(null);
    setEditing({ snap, name });
  };

  const closeEditor = () => {
    setEditing(null);
    setExampleError(null);
  };

  const editingSource = editing?.snap === 'B' ? (draftAxialCodes ?? []) : savedCodes;
  // Snapshot codes are matched to API codes by display name (label).
  const editingCode = editing ? editingSource.find((c) => c.label === editing.name) : undefined;

  const handleSaveExamples = (examples: AxialCodeExamplesUpdate) => {
    if (!editing || !editingCode) return;
    const axialCodeId = editingCode.axialCodeId;
    if (!axialCodeId) {
      setExampleError('This axial code has no id, so its examples cannot be saved.');
      return;
    }

    const patch = {
      positiveExampleTrace: examples.positive?.trace ?? '',
      positiveExampleReasoning: examples.positive?.reasoning ?? '',
      negativeExampleTrace: examples.negative?.trace ?? '',
      negativeExampleReasoning: examples.negative?.reasoning ?? '',
    };
    const apply = (codes: ApiAxialCode[]) =>
      codes.map((c) => (c.axialCodeId === axialCodeId ? { ...c, ...patch } : c));

    // Version B's codes already exist as an inactive result, so both versions save right away.
    updateExamples(
      { axialCodeId, examples },
      {
        onSuccess: () => {
          if (editing.snap === 'B') {
            setDraftAxialCodes((prev) => (prev ? apply(prev) : prev));
          } else {
            queryClient.setQueryData<CurrentAxialCodesResponse>(
              QUERY_KEYS.axialCoding.currentAxialCodesOfVersion(versionId),
              (old) => (old ? { ...old, axialCodes: apply(old.axialCodes) } : old)
            );
          }
          closeEditor();
        },
        onError: (error) => setExampleError(error.message),
      }
    );
  };

  const axialCodesForRegenerate = draftAxialCodes ?? savedCodes;
  const showSingle = snapshotA !== null && snapshotB === null;
  const showComparison = snapshotA !== null && snapshotB !== null;

  return (
    <AxialCodeExamplesProvider value={{ openEditor }}>
      <Flex direction="column" gap="4">
        {/* Page header */}
        <Flex align="start" justify="between">
          <Box>
            <Flex align="center" gap="2">
              <LayoutDashboard size={20} />
              <Text size="6" weight="bold">
                Axial Coding
              </Text>
            </Flex>
            <Text as="p" size="2" mt="1" color="gray" ml="6" style={{ maxWidth: 720 }}>
              Generate, review and approve the LLM-generated axial codes. Expand a code to add or
              edit its examples.
            </Text>
          </Box>
        </Flex>

        {reviewError && (
          <Text role="alert" color="red">
            {reviewError}
          </Text>
        )}
        {safetyReview && <OutputSafetyNotice review={safetyReview} />}

        {!showComparison && (
          <GenerateAxialCodesPanel
            projectId={projectId}
            projectVersionId={versionId}
            axialCodes={axialCodesForRegenerate ?? undefined}
            onGenerated={handleGenerated}
          />
        )}

        {showSingle && (
          <>
            <Box>
              <SectionHead title="Summary" />
              <SnapshotSummaryCard snapshot={snapshotA} />
            </Box>

            <Box pb="9">
              <SectionHead title="Axial codes" />
              <AxialCodeList snapshot={snapshotA} expandedName={expandedCodeName} />
            </Box>
          </>
        )}

        {showComparison && (
          <>
            <InterpretationPanel
              snapshotA={snapshotA}
              snapshotB={snapshotB}
              userFeedback={lastFeedback}
              projectId={projectId}
              projectVersionId={versionId}
              axialCodesForRegen={draftAxialCodes ?? []}
              onRegenerated={handleGenerated}
              onApprove={handleApproveB}
              onDiscard={handleDiscardB}
              isSaving={isSaving}
              comparison={comparison?.result ?? null}
            />

            {comparison && (
              <Box mt="2">
                <ChangesSection
                  comparison={comparison.result}
                  previousCodes={savedCodes}
                  nextCodes={draftAxialCodes ?? []}
                  colorOf={comparison.colorOf}
                  openCodeTextById={openCodeTextById}
                />
              </Box>
            )}

            <Box mt="2">
              <SectionHead title="Version summary" />
              <Grid columns="2" gap="4">
                <SnapshotSummaryCard snapshot={snapshotA} isComparison />
                <SnapshotSummaryCard snapshot={snapshotB} isB isComparison />
              </Grid>
            </Box>

            <Box mt="2" pb="9">
              <SectionHead
                title="Axial Codes"
                subtitle="Side-by-side comparison. Expand any card for open codes and examples."
              />
              <Grid columns="2" gap="4">
                <AxialCodeList snapshot={snapshotA} isComparison expandedName={expandedCodeName} />
                <AxialCodeList snapshot={snapshotB} isB isComparison />
              </Grid>
            </Box>
          </>
        )}

        {editing && editingCode && (
          <NegativeExampleModal
            key={`${editing.snap}-${editing.name}`}
            projectId={projectId}
            projectVersionId={versionId}
            code={editingCode}
            isSaving={isUpdatingExample}
            saveError={exampleError}
            onSave={handleSaveExamples}
            onClose={closeEditor}
          />
        )}
      </Flex>
    </AxialCodeExamplesProvider>
  );
}