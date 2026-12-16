import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { getUploadedTraceReviews, saveUploadedTraceReview } from '../../../../shared/api/judgeFeedback';
import { getJudgeTraceCollectionTraces, getTrace } from '../../../../shared/api/traces';
import UploadedTraceReview from '../UploadedTraceReview';

vi.mock('../../../../shared/api/judgeFeedback', () => ({
  getUploadedTraceReviews: vi.fn(),
  saveUploadedTraceReview: vi.fn(),
}));
vi.mock('../../../../shared/api/traces', () => ({
  getJudgeTraceCollectionTraces: vi.fn(),
  getTrace: vi.fn(),
}));
vi.mock('../../../opencode/traceGroup/LLM/traceMessages', () => ({
  getLlmMessages: vi.fn(() => []),
}));
vi.mock('../../../opencode/traceGroup/LLM/LlmContent', () => ({
  LlmContent: ({ selectedTraceId }: { selectedTraceId: string }) => (
    <div data-testid="uploaded-trace">{selectedTraceId}</div>
  ),
}));

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe('UploadedTraceReview', () => {
  it('saves an acceptability judgment and reasoning for the uploaded trace', async () => {
    vi.mocked(getJudgeTraceCollectionTraces).mockResolvedValue([
      { traceId: 'trace-1', title: 'Uploaded trace' },
    ]);
    vi.mocked(getUploadedTraceReviews).mockResolvedValue([]);
    vi.mocked(getTrace).mockResolvedValue({ traceId: 'trace-1', traceScopes: [] });
    vi.mocked(saveUploadedTraceReview).mockResolvedValue({
      traceId: 'trace-1',
      isAcceptable: false,
      notes: 'Missing required spans',
      reviewedAt: '2026-12-15T00:00:00Z',
    });
    const onClose = vi.fn();
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <UploadedTraceReview
            projectId="project-1"
            versionId="version-1"
            collectionId="collection-1"
            onClose={onClose}
          />
        </Theme>
      </QueryClientProvider>
    );

    expect(await screen.findByTestId('uploaded-trace')).toHaveTextContent('trace-1');
    fireEvent.click(screen.getByRole('button', { name: 'Mark trace unacceptable' }));
    fireEvent.change(screen.getByRole('textbox', { name: 'Reasoning notes' }), {
      target: { value: 'Missing required spans' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Submit judgment' }));

    await waitFor(() => {
      expect(saveUploadedTraceReview).toHaveBeenCalledWith(
        'project-1',
        'version-1',
        'collection-1',
        'trace-1',
        { isAcceptable: false, notes: 'Missing required spans' }
      );
    });
    expect(await screen.findByText('1 of 1 traces judged')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Update judgment' })).toBeEnabled();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('resumes at the first unjudged trace and supports previous and next navigation', async () => {
    vi.mocked(getJudgeTraceCollectionTraces).mockResolvedValue([
      { traceId: 'trace-1', title: 'First trace' },
      { traceId: 'trace-2', title: 'Second trace' },
      { traceId: 'trace-3', title: 'Third trace' },
    ]);
    vi.mocked(getUploadedTraceReviews).mockResolvedValue([
      {
        traceId: 'trace-1',
        isAcceptable: true,
        notes: 'Already judged',
        reviewedAt: '2026-12-15T00:00:00Z',
      },
    ]);
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    vi.mocked(saveUploadedTraceReview).mockResolvedValue({
      traceId: 'trace-2',
      isAcceptable: true,
      notes: 'Reviewed now',
      reviewedAt: '2026-12-15T00:00:00Z',
    });
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <UploadedTraceReview
            projectId="project-1"
            versionId="version-1"
            collectionId="collection-1"
            onClose={vi.fn()}
          />
        </Theme>
      </QueryClientProvider>
    );

    expect(await screen.findByTestId('uploaded-trace')).toHaveTextContent('trace-2');
    expect(screen.getByText('Trace 2 of 3')).toBeInTheDocument();
    expect(screen.getByText('1 of 3 traces judged')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Next' }));
    expect(await screen.findByTestId('uploaded-trace')).toHaveTextContent('trace-3');
    fireEvent.click(screen.getByRole('button', { name: 'Previous' }));
    expect(await screen.findByTestId('uploaded-trace')).toHaveTextContent('trace-2');

    fireEvent.click(screen.getByRole('button', { name: 'Mark trace acceptable' }));
    fireEvent.change(screen.getByRole('textbox', { name: 'Reasoning notes' }), {
      target: { value: 'Reviewed now' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Submit judgment' }));

    expect(await screen.findByTestId('uploaded-trace')).toHaveTextContent('trace-3');
    expect(await screen.findByText('2 of 3 traces judged')).toBeInTheDocument();
  });
});
