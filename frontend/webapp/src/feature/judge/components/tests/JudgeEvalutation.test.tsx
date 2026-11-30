import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, describe, expect, it, vi } from 'vitest';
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
  it('locks the reasoning input after confirming the reasoning', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const onClose = vi.fn();

    render(
      <QueryClientProvider client={queryClient}>
        <Theme>
          <JudgeEvaluation
            projectId="project-1"
            versionId="version-1"
            results={results}
            onClose={onClose}
          />
        </Theme>
      </QueryClientProvider>
    );

    const dialog = await screen.findByRole('dialog', { name: 'Evaluate results' });
    expect(dialog).toHaveStyle({ height: '90vh', maxHeight: '90vh' });
    expect(screen.getByRole('button', { name: 'Close evaluation' })).toBeInTheDocument();
    expect(screen.getByText('Verdict review')).toBeInTheDocument();
    expect(screen.getByText('Reasoning review')).toBeInTheDocument();
    const reasoningInput = screen.getByRole('textbox', { name: 'Your reasoning notes' });
    expect(reasoningInput).toBeEnabled();
    fireEvent.change(reasoningInput, { target: { value: 'Reviewed reasoning' } });
    expect(reasoningInput).toHaveValue('Reviewed reasoning');

    fireEvent.click(screen.getByRole('button', { name: 'Confirm reasoning' }));
    expect(reasoningInput).toBeDisabled();
    expect(reasoningInput).toHaveValue('Reviewed reasoning');

    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    expect(reasoningInput).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Reject reasoning' })).toHaveAttribute(
      'aria-pressed',
      'true'
    );

    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(await screen.findByTestId('loaded-trace')).toHaveTextContent('trace-1');

    fireEvent.click(screen.getByRole('button', { name: 'Reject verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    expect(screen.getByRole('button', { name: 'Reject verdict' })).toHaveAttribute(
      'aria-pressed',
      'false'
    );
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(await screen.findByTestId('loaded-trace')).toHaveTextContent('trace-2');
    expect(reasoningInput).toHaveValue('');
    expect(reasoningInput).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Accept verdict' })).toHaveAttribute(
      'aria-pressed',
      'false'
    );

    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Reject reasoning' }));
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
