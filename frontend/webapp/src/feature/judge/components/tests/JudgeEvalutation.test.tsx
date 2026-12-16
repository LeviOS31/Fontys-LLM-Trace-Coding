import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { BASE_URL } from '../../../../shared/api/api';
import { getTrace } from '../../../../shared/api/traces';
import type { JudgeResult } from '../../hooks/judgeUtils';
import JudgeEvaluation from '../JudgeEvalutation';

vi.mock('../../../../shared/api/traces', () => ({ getTrace: vi.fn() }));
vi.mock('../../../../shared/api/rawllmoutput', () => ({ getRawLLMOutputById: vi.fn() }));
vi.mock('../../../opencode/traceGroup/LLM/traceMessages', () => ({
  getLlmMessages: vi.fn(() => []),
}));
vi.mock('../../../opencode/traceGroup/LLM/LlmContent', () => ({
  LlmContent: ({ selectedTraceId }: { selectedTraceId: string }) => (
    <div data-testid="loaded-trace">{selectedTraceId}</div>
  ),
}));

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.clearAllMocks();
});

const results: JudgeResult[] = [
  {
    traceId: 'trace-1',
    status: 'success',
    verdict: 'true',
    reasoning: null,
    error: null,
    judgingTrace: true,
  },
  {
    traceId: 'trace-2',
    status: 'success',
    verdict: 'false',
    reasoning: null,
    error: null,
    judgingTrace: true,
  },
];

describe('JudgeEvaluation', () => {
  it('shows saved feedback read-only and allows editing it', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    const fetchMock = vi.fn(async () => ({
        ok: true,
        status: 200,
        json: async () => ({
          traceId: 'trace-1',
          judgedTraceFeedbackId: 'feedback-1',
          verdictFeedback: true,
          reasoningFeedback: false,
          reasoningFeedbackText: 'Saved review notes',
        }),
      }) as Response);
    vi.stubGlobal('fetch', fetchMock);
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={new Set(['trace-1'])}
            onTraceEvaluated={vi.fn()}
            results={results}
            initialTraceId="trace-1"
            continueAfterSubmit={false}
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    const reasoningInput = await screen.findByRole('textbox', { name: 'Your reasoning notes' });
    await waitFor(() => expect(reasoningInput).toHaveValue('Saved review notes'));
    expect(reasoningInput).toHaveValue('Saved review notes');
    expect(
      screen
        .getByTestId('evaluation-feedback-scroll-panel')
        .querySelector('[data-radix-scroll-area-viewport]')
    ).not.toBeNull();
    expect(reasoningInput).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Accept verdict' })).toHaveAttribute(
      'aria-pressed',
      'true'
    );
    expect(screen.getByRole('button', { name: 'Accept verdict' })).toBeDisabled();
    expect(fetchMock).toHaveBeenCalledWith(
      new URL(
        `/v1/projects/project-1/versions/version-1/judgecollection/collection-1/judge-runs/run-1/trace/trace-1/feedback`,
        BASE_URL
      ),
      expect.objectContaining({ method: 'GET' })
    );
    expect(screen.getByRole('button', { name: 'Reject reasoning' })).toHaveAttribute(
      'aria-pressed',
      'true'
    );

    fireEvent.click(screen.getByRole('button', { name: 'Edit feedback' }));
    expect(reasoningInput).toBeEnabled();
    fireEvent.change(reasoningInput, { target: { value: 'Updated review notes' } });
    expect(reasoningInput).toHaveValue('Updated review notes');
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        new URL(
          `/v1/projects/project-1/versions/version-1/judgecollection/collection-1/judge-runs/run-1/trace/trace-1/feedback/feedback-1`,
          BASE_URL
        ),
        expect.objectContaining({
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({
            verdictFeedback: true,
            reasoningFeedback: false,
            reasoningFeedbackText: 'Updated review notes',
          }),
        })
      )
    );
  });

  it('requires reasoning notes and submits with the button or Enter', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const onClose = vi.fn();
    const evaluatedTraceIds = new Set<string>();
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
      if (init?.method === 'POST') {
        return {
          ok: true,
          status: 200,
          json: async () => ({ judgedTraceFeedbackId: 'feedback-1' }),
        } as Response;
      }
      return {
        ok: true,
        status: 200,
        json: async () => ({ judgedTraceFeedbacks: [] }),
      } as Response;
    });
    vi.stubGlobal('fetch', fetchMock);

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={evaluatedTraceIds}
            onTraceEvaluated={(traceId) => evaluatedTraceIds.add(traceId)}
            results={results}
            onClose={onClose}
          />
        </Theme>
      </QueryClientProvider>
    );

    await screen.findByText('Verdict review');
    expect(screen.getByRole('button', { name: 'Close evaluation' })).toBeInTheDocument();
    expect(screen.getByText('Verdict review')).toBeInTheDocument();
    expect(screen.getByText('Reasoning review')).toBeInTheDocument();
    const reasoningInput = await screen.findByRole('textbox', { name: 'Your reasoning notes' });
    expect(reasoningInput).toBeEnabled();
    fireEvent.change(reasoningInput, { target: { value: 'Reviewed reasoning' } });
    expect(reasoningInput).toHaveValue('Reviewed reasoning');

    fireEvent.click(screen.getByRole('button', { name: 'Confirm reasoning' }));
    expect(reasoningInput).toBeEnabled();
    expect(reasoningInput).toHaveValue('Reviewed reasoning');

    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    expect(reasoningInput).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Reject reasoning' })).toHaveAttribute(
      'aria-pressed',
      'true'
    );
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(fetchMock.mock.calls.filter(([, options]) => options?.method === 'POST')).toHaveLength(
      0
    );
    expect(await screen.findByTestId('loaded-trace')).toHaveTextContent('trace-1');

    fireEvent.click(screen.getByRole('button', { name: 'Reject verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    expect(screen.getByRole('button', { name: 'Reject verdict' })).toHaveAttribute(
      'aria-pressed',
      'false'
    );
    //expect(screen.getByRole('button', { name: 'Submit feedback' })).toBeDisabled();
    fireEvent.change(reasoningInput, { target: { value: '   ' } });
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(fetchMock.mock.calls.filter(([, options]) => options?.method === 'POST')).toHaveLength(
      0
    );
    fireEvent.change(reasoningInput, { target: { value: 'Assessment notes' } });
    expect(screen.getByRole('button', { name: 'Submit feedback' })).toBeEnabled();
    fireEvent.click(screen.getByRole('button', { name: 'Submit feedback' }));
    await waitFor(() => expect(screen.getByTestId('loaded-trace')).toHaveTextContent('trace-2'));
    expect(fetchMock).toHaveBeenCalledWith(
      new URL(
        `/v1/projects/project-1/versions/version-1/judgecollection/collection-1/judge-runs/run-1/feedback`,
        BASE_URL
      ),
      expect.objectContaining({
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          judgeTemplateId: 'template-1',
          traceId: 'trace-1',
          verdictFeedback: true,
          reasoningFeedback: false,
          reasoningFeedbackText: 'Assessment notes',
        }),
      })
    );
    expect(reasoningInput).toHaveValue('');
    expect(reasoningInput).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Accept verdict' })).toHaveAttribute(
      'aria-pressed',
      'false'
    );

    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    fireEvent.change(reasoningInput, { target: { value: 'Final notes' } });
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(fetchMock.mock.calls.filter(([, options]) => options?.method === 'POST')).toHaveLength(
      2
    );
    expect(await screen.findByText('2 of 2 traces evaluated')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('puts submitted feedback in the query cache, so reopening the trace shows it without refetching', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    vi.stubGlobal(
      'fetch',
      vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) =>
        init?.method === 'POST'
          ? ({ ok: true, status: 200, json: async () => ({ judgedTraceFeedbackId: 'feedback-1' }) } as Response)
          : ({ ok: true, status: 200, json: async () => ({ judgedTraceFeedbacks: [] }) } as Response)
      )
    );

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={new Set()}
            onTraceEvaluated={vi.fn()}
            results={results}
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    const reasoningInput = await screen.findByRole('textbox', { name: 'Your reasoning notes' });
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    fireEvent.change(reasoningInput, { target: { value: 'Assessment notes' } });
    fireEvent.click(screen.getByRole('button', { name: 'Submit feedback' }));
    await waitFor(() => expect(screen.getByTestId('loaded-trace')).toHaveTextContent('trace-2'));

    expect(
      queryClient.getQueryData(['judgeTraceFeedback', 'project-1', 'version-1', 'collection-1', 'run-1', 'trace-1'])
    ).toEqual({
      verdictFeedback: true,
      reasoningFeedback: false,
      reasoningFeedbackText: 'Assessment notes',
      judgedTraceFeedbackId: 'feedback-1',
    });
  });

  it('keeps the trace open and displays an error when feedback submission fails', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    vi.stubGlobal(
      'fetch',
      vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
        if (init?.method === 'POST') return { ok: false, status: 500 } as Response;
        return {
          ok: true,
          status: 200,
          json: async () => ({ judgedTraceFeedbacks: [] }),
        } as Response;
      })
    );
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={new Set()}
            onTraceEvaluated={vi.fn()}
            results={results}
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    const reasoningInput = await screen.findByRole('textbox', { name: 'Your reasoning notes' });
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.change(reasoningInput, { target: { value: 'Assessment notes' } });
    fireEvent.click(screen.getByRole('button', { name: 'Confirm reasoning' }));
    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });

    expect(await screen.findByRole('alert')).toHaveTextContent('Feedback submission failed (500)');
    expect(screen.getByText('Trace 1 of 2')).toBeInTheDocument();
  });

  it('requires reasoning notes when both reviews are accepted', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({ judgedTraceFeedbackId: 'feedback-1' }),
    });
    vi.stubGlobal('fetch', fetchMock);
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={new Set()}
            onTraceEvaluated={vi.fn()}
            results={[results[0]]}
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    const reasoningInput = await screen.findByRole('textbox', { name: 'Your reasoning notes' });
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm reasoning' }));
    expect(reasoningInput).toBeEnabled();
    expect(reasoningInput).toBeRequired();
    expect(screen.getByRole('button', { name: 'Submit feedback' })).toBeDisabled();

    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(fetchMock).not.toHaveBeenCalled();

    fireEvent.change(reasoningInput, { target: { value: 'Looks correct.' } });
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });

    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        expect.any(URL),
        expect.objectContaining({
          method: 'POST',
          body: JSON.stringify({
            judgeTemplateId: 'template-1',
            traceId: 'trace-1',
            verdictFeedback: true,
            reasoningFeedback: true,
            reasoningFeedbackText: 'Looks correct.',
          }),
        })
      )
    );
  });

  it('skips traces that already have feedback when the modal opens', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => ({
        ok: true,
        status: 200,
        json: async () => ({
          judgedTraceFeedbackId: 'feedback-1',
          verdictFeedback: true,
          reasoningFeedback: false,
          reasoningFeedbackText: 'Saved review notes',
        }),
      }))
    );
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            judgeCollectionId="collection-1"
            judgeRunId="run-1"
            judgeTemplateId="template-1"
            evaluatedTraceIds={new Set(['trace-1'])}
            onTraceEvaluated={vi.fn()}
            results={results}
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    expect(await screen.findByTestId('loaded-trace')).toHaveTextContent('trace-2');
    expect(screen.getByText('Trace 2 of 2')).toBeInTheDocument();
    expect(screen.getByText('1 of 2 traces evaluated')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Previous result' })).toBeEnabled();

    fireEvent.click(screen.getByRole('button', { name: 'Previous result' }));
    await waitFor(() =>
      expect(screen.getByTestId('loaded-trace')).toHaveTextContent('trace-1')
    );
    expect(await screen.findByRole('textbox', { name: 'Your reasoning notes' })).toHaveValue(
      'Saved review notes'
    );
    expect(screen.getByRole('textbox', { name: 'Your reasoning notes' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Next result' })).toBeEnabled();

    fireEvent.click(screen.getByRole('button', { name: 'Next result' }));
    await waitFor(() =>
      expect(screen.getByTestId('loaded-trace')).toHaveTextContent('trace-2')
    );
    expect(screen.getByText('Trace 2 of 2')).toBeInTheDocument();
  });
});
