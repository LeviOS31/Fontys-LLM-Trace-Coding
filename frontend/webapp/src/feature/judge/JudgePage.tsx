import { useCallback, useEffect, useMemo, useState } from 'react';
import { Navigate, useParams } from 'react-router';
import { Box, Flex, Text } from '@radix-ui/themes';
import { Gavel } from 'lucide-react';
import { BASE_URL } from '../../shared/api/api';
import JudgeCollectionOverview from './components/JudgeCollectionOverview';
import JudgeOverview from './components/JudgeOverview';
import JudgeRunDetails from './components/JudgeRunDetails';
import RunJudgePanel, { type JudgeMode } from './components/JudgeRunPanel';
import UploadedTraceReview from './components/UploadedTraceReview';
import TemplateEditor from './components/TemplateEditor';
import {
  isJudgeResponse,
  type JudgeCollection,
  type JudgeResult,
  type JudgeRunListItem,
  type JudgeRunSummary,
  type JudgeRunTotals,
  type JudgeTemplate,
  type RunError,
} from './hooks/judgeUtils';
import type { RawData } from './hooks/rawDataUtils';

type PageParams = { id: string; versionId: string };
type CollectionListResponse = { judgeCollections: JudgeCollection[] };
type RunListResponse = { judgeRuns: JudgeRunSummary[]; totals: JudgeRunTotals };

const PAGE_SIZE = 20;
const EMPTY_TOTALS: JudgeRunTotals = {
  runs: 0,
  totalCount: 0,
  trueCount: 0,
  falseCount: 0,
  failedCount: 0,
};

function getSavedMode(storageKey: string | null): JudgeMode {
  if (!storageKey || typeof window === 'undefined') return 'run';
  return window.localStorage.getItem(storageKey) === 'testing' ? 'testing' : 'run';
}

export default function JudgePage() {
  const { id: projectId, versionId } = useParams<PageParams>();
  const modeStorageKey = projectId && versionId ? `judge-mode:${projectId}:${versionId}` : null;

  const [templates, setTemplates] = useState<JudgeTemplate[]>([]);
  const [templateIds, setTemplateIds] = useState<string[]>([]);
  const [editingTemplateId, setEditingTemplateId] = useState<string | null>(null);
  const [mode, setMode] = useState<JudgeMode>(() => getSavedMode(modeStorageKey));
  const [selectedTraceCollectionIds, setSelectedTraceCollectionIds] = useState<string[]>([]);
  const [reviewingTraceCollectionId, setReviewingTraceCollectionId] = useState<string | null>(null);

  const [rawdatas] = useState<RawData[]>([]);
  const [rawDataIds, setRawDataIds] = useState<string[]>([]);

  const [collections, setCollections] = useState<JudgeCollection[]>([]);
  const [collectionsLoading, setCollectionsLoading] = useState(false);
  const [selectedCollectionId, setSelectedCollectionId] = useState<string | null>(null);

  const [summaries, setSummaries] = useState<JudgeRunSummary[]>([]);
  const [totals, setTotals] = useState<JudgeRunTotals>(EMPTY_TOTALS);
  const [listLoading, setListLoading] = useState(false);
  const [selectedRunId, setSelectedRunId] = useState<string | null>(null);
  const [results, setResults] = useState<JudgeResult[] | null>(null);
  const [resultsLoading, setResultsLoading] = useState(false);

  const [running, setRunning] = useState(false);
  const [error, setError] = useState<RunError | null>(null);

  useEffect(() => {
    setMode(getSavedMode(modeStorageKey));
  }, [modeStorageKey]);

  const collectionListUrl = useCallback(() => {
    const url = new URL(
      `/v1/projects/${projectId}/versions/${versionId}/judgecollection`,
      BASE_URL
    );
    url.searchParams.set('isEvaluation', String(mode === 'run'));
    return url;
  }, [projectId, versionId, mode]);

  const collectionUrl = useCallback(
    (judgeCollectionId: string) =>
      new URL(
        `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}`,
        BASE_URL
      ),
    [projectId, versionId]
  );

  const runListUrl = useCallback(
    (judgeCollectionId: string) =>
      new URL(
        `/v1/projects/${projectId}/versions/${versionId}/judgecollections/${judgeCollectionId}/judge-runs`,
        BASE_URL
      ),
    [projectId, versionId]
  );

  const runUrl = useCallback(
    (judgeCollectionId: string, judgeRunId: string) =>
      new URL(
        `/v1/projects/${projectId}/versions/${versionId}/judgecollection/${judgeCollectionId}/judge-runs/${judgeRunId}`,
        BASE_URL
      ),
    [projectId, versionId]
  );

  const loadTemplates = useCallback(() => {
    if (!projectId || !versionId) return;
    const endpoint = `${BASE_URL.replace(/\/$/, '')}/v1/projects/${projectId}/versions/${versionId}/judge-templates`;
    fetch(endpoint)
      .then((r) => r.json())
      .then((d: { judgeTemplates: JudgeTemplate[] }) => setTemplates(d.judgeTemplates));
  }, [projectId, versionId]);

  useEffect(() => {
    loadTemplates();
  }, [loadTemplates]);

  const loadCollections = useCallback(
    async (signal?: AbortSignal) => {
      if (!projectId || !versionId) return;
      setCollectionsLoading(true);
      try {
        const res = await fetch(collectionListUrl(), { signal });
        if (!res.ok) throw new Error(`Failed to load collections (${res.status})`);
        const data: CollectionListResponse = await res.json();
        setCollections(
          [...data.judgeCollections].sort(
            (a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime()
          )
        );
      } catch (err) {
        if ((err as Error).name !== 'AbortError') {
          setError({ message: 'Could not load judge collections.', raw: String(err) });
        }
      } finally {
        if (!signal?.aborted) setCollectionsLoading(false);
      }
    },
    [projectId, versionId, collectionListUrl]
  );

  useEffect(() => {
    const controller = new AbortController();
    loadCollections(controller.signal);
    return () => controller.abort();
  }, [loadCollections]);

  const loadRuns = useCallback(
    async (judgeCollectionId: string, offset = 0, signal?: AbortSignal) => {
      setListLoading(true);
      try {
        const url = runListUrl(judgeCollectionId);
        url.searchParams.set('limit', String(PAGE_SIZE));
        url.searchParams.set('offset', String(offset));
        const res = await fetch(url, { signal });
        if (!res.ok) throw new Error(`Failed to load runs (${res.status})`);
        const data: RunListResponse = await res.json();
        setSummaries((prev) => (offset === 0 ? data.judgeRuns : [...prev, ...data.judgeRuns]));
        setTotals(data.totals);
        return data.judgeRuns;
      } catch (err) {
        if ((err as Error).name !== 'AbortError') {
          setError({ message: 'Could not load judge runs.', raw: String(err) });
        }
        return null;
      } finally {
        if (!signal?.aborted) setListLoading(false);
      }
    },
    [runListUrl]
  );

  useEffect(() => {
    setSummaries([]);
    setTotals(EMPTY_TOTALS);
    setSelectedRunId(null);
    if (!selectedCollectionId) return;

    const controller = new AbortController();
    loadRuns(selectedCollectionId, 0, controller.signal);
    return () => controller.abort();
  }, [selectedCollectionId, loadRuns]);

  useEffect(() => {
    if (!selectedRunId || !selectedCollectionId) {
      setResults(null);
      return;
    }
    const controller = new AbortController();
    setResults(null);
    setResultsLoading(true);
    fetch(runUrl(selectedCollectionId, selectedRunId), { signal: controller.signal })
      .then(async (res) => {
        if (!res.ok) throw new Error(`Failed to load run (${res.status})`);
        const data: { results: JudgeResult[] } = await res.json();
        console.log('Fetched results:', data.results);
        setResults(data.results);
      })
      .catch((err) => {
        if ((err as Error).name !== 'AbortError') {
          setError({ message: 'Could not load the run.', raw: String(err) });
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setResultsLoading(false);
      });
    return () => controller.abort();
  }, [selectedRunId, selectedCollectionId, runUrl]);

  const activeTemplates = useMemo(() => templates.filter((t) => !t.isDeprecated), [templates]);
  const editingTemplate = templates.find((t) => t.id === editingTemplateId) ?? null;
  const selectedCollection =
    collections.find((collection) => collection.judgeCollectionId === selectedCollectionId) ?? null;
  const runs: JudgeRunListItem[] = summaries.map((summary) => ({
    ...summary,
    name:
      templates.find(
        (template) => template.id.toLowerCase() === summary.judgeTemplateId?.toLowerCase()
      )?.name ?? null,
  }));
  const selectedRun = runs.find((run) => run.judgeRunId === selectedRunId) ?? null;
  const hasMore = summaries.length < totals.runs;

  // Judge run: every active template. Template testing: only the ones picked in the select.
  const selectedTemplates =
    mode === 'run' ? activeTemplates : activeTemplates.filter((t) => templateIds.includes(t.id));

  if (!projectId || !versionId) return <Navigate to="/404" replace />;

  const runJudge = async () => {
    if (selectedTemplates.length === 0) return;
    setRunning(true);
    setError(null);

    console.log('selected raw data files: ', rawDataIds);

    try {
      const url = new URL(`/v1/projects/${projectId}/versions/${versionId}/judge`, BASE_URL);
      const res = await fetch(url.toString(), {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          judgeTemplateIds: selectedTemplates.map((template) => template.id),
          RawLLMOutputIds: rawDataIds,
          traceCollectionIds: selectedTraceCollectionIds,
          isEvaluation: mode === 'run',
        }),
      });
      const data: unknown = await res.json();

      if (res.ok && isJudgeResponse(data)) {
        await loadCollections();
        setSelectedRunId(null);
        setSelectedCollectionId(data.judgeCollectionId);
      } else {
        setError({
          message: res.ok
            ? 'The judge returned an unexpected response.'
            : `Request failed (${res.status}).`,
          raw: JSON.stringify(data, null, 2),
        });
      }
    } catch (err) {
      setError({ message: 'Request failed.', raw: String(err) });
    } finally {
      setRunning(false);
    }
  };

  const rerunImprovedTemplate = async (
    sourceRun: JudgeRunListItem,
    sourceResults: JudgeResult[] | null
  ) => {
    if (!sourceResults?.length) {
      setError({ message: 'Cannot rerun this judge run without its results.', raw: '' });
      return;
    }

    const judgeTemplateId =
      sourceRun.judgeTemplateId ??
      sourceResults.find((result) => result.judgeTemplateId)?.judgeTemplateId;
    if (!judgeTemplateId) {
      setError({ message: 'Could not identify the judge template for this run.', raw: '' });
      return;
    }

    setRunning(true);
    setError(null);
    try {
      const url = new URL(`/v1/projects/${projectId}/versions/${versionId}/judge`, BASE_URL);
      const res = await fetch(url.toString(), {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          judgeTemplateIds: [judgeTemplateId],
          traceIds: sourceResults
            .filter((result) => result.judgingTrace)
            .map((result) => result.traceId),
          rawLLMOutputIds: sourceResults
            .filter((result) => !result.judgingTrace)
            .map((result) => result.traceId),
          isEvaluation: false,
        }),
      });
      const data: unknown = await res.json();
      if (!res.ok || !isJudgeResponse(data)) {
        setError({
          message: res.ok
            ? 'The judge returned an unexpected response.'
            : `Request failed (${res.status}).`,
          raw: JSON.stringify(data, null, 2),
        });
        return;
      }

      await loadCollections();
      setSelectedCollectionId(data.judgeCollectionId);
      const latestRuns = await loadRuns(data.judgeCollectionId);
      setSelectedRunId(latestRuns?.[0]?.judgeRunId ?? null);
    } catch (err) {
      setError({ message: 'Request failed.', raw: String(err) });
    } finally {
      setRunning(false);
    }
  };

  const deleteRun = async (judgeRunId: string): Promise<boolean> => {
    if (!selectedCollectionId) return false;
    setError(null);
    try {
      const res = await fetch(runUrl(selectedCollectionId, judgeRunId), { method: 'DELETE' });
      if (!res.ok) {
        setError({ message: `Could not delete run (${res.status}).`, raw: await res.text() });
        return false;
      }
      setSelectedRunId(null);
      await loadRuns(selectedCollectionId, 0);
      return true;
    } catch (err) {
      setError({ message: 'Could not delete run.', raw: String(err) });
      return false;
    }
  };

  const saveFeedback = async (judgeRunId: string, feedback: string): Promise<boolean> => {
    if (!selectedCollectionId) return false;
    try {
      const url = runUrl(selectedCollectionId, judgeRunId);
      url.pathname += '/feedback';
      const res = await fetch(url, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ feedback }),
      });
      if (!res.ok) return false;
      setSummaries((current) =>
        current.map((s) => (s.judgeRunId === judgeRunId ? { ...s, feedback: feedback || null } : s))
      );
      return true;
    } catch {
      return false;
    }
  };

  const renameCollection = async (judgeCollectionId: string, name: string) => {
    setError(null);
    try {
      const res = await fetch(collectionUrl(judgeCollectionId), {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name }),
      });

      if (!res.ok) {
        setError({
          message: `Could not rename judge collection (${res.status}).`,
          raw: await res.text(),
        });
        return false;
      }

      setCollections((current) =>
        current.map((collection) =>
          collection.judgeCollectionId === judgeCollectionId ? { ...collection, name } : collection
        )
      );
      return true;
    } catch (err) {
      setError({ message: 'Could not rename judge collection.', raw: String(err) });
      return false;
    }
  };

  const deleteCollection = async (judgeCollectionId: string) => {
    setError(null);
    try {
      const res = await fetch(collectionUrl(judgeCollectionId), { method: 'DELETE' });
      if (!res.ok) {
        setError({
          message: `Could not delete judge collection (${res.status}).`,
          raw: await res.text(),
        });
        return false;
      }

      setCollections((current) =>
        current.filter((collection) => collection.judgeCollectionId !== judgeCollectionId)
      );
      if (selectedCollectionId === judgeCollectionId) {
        setSelectedCollectionId(null);
        setSelectedRunId(null);
        setSummaries([]);
        setTotals(EMPTY_TOTALS);
        setResults(null);
      }
      return true;
    } catch (err) {
      setError({ message: 'Could not delete judge collection.', raw: String(err) });
      return false;
    }
  };

  return (
    <Flex direction="column" gap="4">
      <Flex align="start" justify="between">
        <Box>
          <Flex align="center" gap="2">
            <Gavel size={20} />
            <Text size="6" weight="bold">
              Judge
            </Text>
          </Flex>
          <Text as="p" size="2" mt="1" color="gray" ml="6" style={{ maxWidth: 720 }}>
            Run the judge on selected traces and review results by collection and run.
          </Text>
        </Box>
      </Flex>

      <RunJudgePanel
        templates={activeTemplates}
        onTemplateChange={(updatedIds: string[]) => setTemplateIds(updatedIds)}
        mode={mode}
        onModeChange={(m) => {
          setMode(m);
          if (modeStorageKey) window.localStorage.setItem(modeStorageKey, m);
          setTemplateIds([]);
          setSelectedTraceCollectionIds([]);
          setReviewingTraceCollectionId(null);
          setRawDataIds([]);
          setSelectedCollectionId(null);
          setSelectedRunId(null);
        }}
        projectId={projectId}
        versionId={versionId}
        onCollectionChange={setSelectedTraceCollectionIds}
        onReviewUploadedTraces={() => {
          const collectionId = selectedTraceCollectionIds[0];
          if (collectionId) setReviewingTraceCollectionId(collectionId);
        }}
        onRun={runJudge}
        canRun={
          !running &&
          selectedTemplates.length > 0 &&
          (selectedTraceCollectionIds.length > 0 || rawDataIds.length > 0)
        }
        loading={running}
        error={error}
        selectedTemplates={selectedTemplates}
        onEditTemplate={setEditingTemplateId}
        rawdatas={rawdatas}
        onRawDataChange={setRawDataIds}
      />

      {selectedRun && selectedCollection ? (
        <JudgeRunDetails
          key={selectedRun.judgeRunId}
          run={selectedRun}
          judgeCollectionId={selectedCollection.judgeCollectionId}
          projectId={projectId}
          versionId={versionId}
          results={results}
          resultsLoading={resultsLoading}
          onBack={() => setSelectedRunId(null)}
          evaluating={mode === 'testing'}
          onRunImprovedTemplate={() => rerunImprovedTemplate(selectedRun, results)}
        />
      ) : selectedCollection ? (
        <JudgeOverview
          collectionName={selectedCollection.name}
          runs={runs}
          totals={totals}
          hasMore={hasMore}
          loading={listLoading}
          onBack={() => setSelectedCollectionId(null)}
          onLoadMore={() => loadRuns(selectedCollection.judgeCollectionId, summaries.length)}
          onSelect={setSelectedRunId}
          onDelete={deleteRun}
          onFeedback={mode === 'testing' ? saveFeedback : undefined}
        />
      ) : (
        <JudgeCollectionOverview
          collections={collections}
          loading={collectionsLoading}
          onRename={renameCollection}
          onDelete={deleteCollection}
          onSelect={(judgeCollectionId) => {
            setError(null);
            setSelectedCollectionId(judgeCollectionId);
          }}
        />
      )}

      {editingTemplate && (
        <TemplateEditor
          template={editingTemplate}
          projectId={projectId}
          versionId={versionId}
          onClose={() => setEditingTemplateId(null)}
          onChanged={loadTemplates}
        />
      )}
      {reviewingTraceCollectionId && (
        <UploadedTraceReview
          projectId={projectId}
          versionId={versionId}
          collectionId={reviewingTraceCollectionId}
          onClose={() => setReviewingTraceCollectionId(null)}
        />
      )}
    </Flex>
  );
}
