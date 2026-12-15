import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { getTrace } from '../../../../shared/api/traces';
import type { JudgeResult, JudgeRunListItem } from '../../hooks/judgeUtils';
import JudgeRunDetails from '../JudgeRunDetails';

vi.mock('../../../../shared/api/traces', () => ({ getTrace: vi.fn() }));
vi.mock('../../../opencode/traceGroup/LLM/LlmContent', () => ({
  LlmContent: () => <div data-testid="loaded-trace-content" />,
}));
vi.mock('../JudgeTraceDialog', () => ({ default: () => null }));

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const run: JudgeRunListItem = {
  judgeRunId: 'run-1',
  judgeTemplateId: 'template-1',
  name: 'Template name',
  createdAt: '2025-01-15T12:00:00Z',
  totalCount: 3,
  trueCount: 2,
  falseCount: 1,
  failedCount: 0,
  feedback: null,
};

const results: JudgeResult[] = [
  {
    traceId: 'trace-1',
    status: 'success',
    verdict: 'true',
    reasoning: 'Looks right',
    error: null,
    judgingTrace: true,
  },
  {
    traceId: 'trace-2',
    status: 'failed',
    verdict: null,
    reasoning: null,
    error: 'Timeout',
    judgingTrace: true,
  },
];

type Overrides = Partial<React.ComponentProps<typeof JudgeRunDetails>>;

function renderDetails(
  overrides: Overrides = {},
  feedbackResponse: { ok: boolean; status: number; json?: () => Promise<unknown> } = {
    ok: false,
    status: 404,
  },
  fetchImplementation?: typeof fetch
) {
  vi.stubGlobal(
    'fetch',
    fetchImplementation ??
      vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
        if (init?.method === 'POST') {
          return {
            ok: true,
            status: 200,
            json: async () => ({ judgedTraceFeedbackId: 'feedback-1' }),
          };
        }
        return feedbackResponse;
      })
  );
  const props: React.ComponentProps<typeof JudgeRunDetails> = {
    run,
    judgeCollectionId: 'collection-1',
    projectId: 'project-1',
    versionId: 'version-1',
    results,
    resultsLoading: false,
    onBack: vi.fn(),
    evaluating: false,
    onRunImprovedTemplate: vi.fn(),
    ...overrides,
  };
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  render(
    <QueryClientProvider client={queryClient}>
      <Theme>
        <JudgeRunDetails {...props} />
      </Theme>
    </QueryClientProvider>
  );
  return props;
}

// "Results" is both a stat label (<p>) and a section heading, so filter on the tag.
function statValue(label: string) {
  const el = screen.getAllByText(label).find((node) => node.tagName === 'P');
  return el?.nextElementSibling?.textContent;
}

describe('JudgeRunDetails', () => {
  it('shows the run label, run id and summary statistics', () => {
    renderDetails();
    expect(screen.getByText('Template name')).toBeInTheDocument();
    expect(screen.getByText('run-1')).toBeInTheDocument();
    expect(statValue('Results')).toBe('3');
    expect(statValue('Verdict true')).toBe('2 (66.7%)');
    expect(statValue('Verdict false')).toBe('1 (33.3%)');
    expect(statValue('Failed')).toBe('0');
  });

  it('renders one card per result in the formatted view', () => {
    renderDetails();
    expect(screen.getByText('trace-1')).toBeInTheDocument();
    expect(screen.getByText('trace-2')).toBeInTheDocument();
    expect(screen.getByText('Timeout')).toBeInTheDocument();
  });

  it('marks traces with saved feedback as evaluated', async () => {
    renderDetails(
      {},
      {
        ok: true,
        status: 200,
        json: async () => ({ judgedTraceFeedbacks: [{ traceId: 'trace-1' }] }),
      }
    );

    expect(await screen.findByText('Evaluated')).toBeInTheDocument();
    expect(
      screen.getByRole('button', { name: 'View LLM content for trace trace-2' })
    ).toBeInTheDocument();
    expect(screen.queryAllByText('Evaluated')).toHaveLength(1);
  });

  it('evaluates the clicked trace only when opened from a result card', async () => {
    vi.mocked(getTrace).mockImplementation(async (_projectId, _versionId, traceId) => ({
      traceId,
      traceScopes: [],
    }));
    renderDetails(
      { evaluating: true },
      {
        ok: true,
        status: 200,
        json: async () => ({ judgedTraceFeedbacks: [] }),
      }
    );

    fireEvent.click(screen.getByRole('button', { name: 'View LLM content for trace trace-2' }));
    expect(await screen.findByRole('dialog', { name: 'Judge evaluation results' })).toBeInTheDocument();
    expect(screen.getByText('Trace 2 of 2')).toBeInTheDocument();
    expect(await screen.findByTestId('loaded-trace-content')).toBeInTheDocument();

    const reasoningInput = screen.getByRole('textbox', { name: 'Your reasoning notes' });
    fireEvent.click(screen.getByRole('button', { name: 'Accept verdict' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm reasoning' }));
    fireEvent.change(reasoningInput, { target: { value: 'Reviewed this trace.' } });
    fireEvent.keyDown(reasoningInput, { key: 'Enter', code: 'Enter' });

    await waitFor(() =>
      expect(
        screen.queryByRole('dialog', { name: 'Judge evaluation results' })
      ).not.toBeInTheDocument()
    );
    expect(getTrace).toHaveBeenCalledTimes(1);
  });

  it('generates, edits, and saves an improvement from existing evaluations', async () => {
    const rerunTemplate = vi.fn();
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
      if (init?.method === 'POST') {
        return {
          ok: true,
          status: 200,
          json: async () => ({
            guidelineSummary: 'Require evidence for every criterion.',
            originalTemplateContent:
              'Judge prompt\nJudging Guidelines:\n- Base guideline\n\nScoring rubric:\n- Rubric',
            proposedTemplateContent:
              'Judge prompt\nJudging Guidelines:\n- Require evidence for each criterion.\n\nScoring rubric:\n- Rubric',
          }),
        } as Response;
      }
      if (init?.method === 'PUT') {
        return { ok: true, status: 200 } as Response;
      }
      return {
        ok: true,
        status: 200,
        json: async () => ({ judgedTraceFeedbacks: [{ traceId: 'trace-1' }] }),
      } as Response;
    });
    renderDetails(
      { evaluating: true, onRunImprovedTemplate: rerunTemplate },
      { ok: false, status: 404 },
      fetchMock as typeof fetch
    );

    fireEvent.click(await screen.findByRole('button', { name: /Improve the Judge/ }));

    expect(await screen.findByRole('textbox', { name: 'Guideline summary' })).toHaveValue(
      'Require evidence for every criterion.'
    );
    const preview = screen.getByRole('region', { name: 'Proposed template changes' });
    expect(
      within(preview).getByText('+ - Require evidence for each criterion.').style.backgroundColor
    ).toBe('var(--green-3)');
    expect(within(preview).getByText('- - Base guideline').style.backgroundColor).toBe(
      'var(--red-3)'
    );
    const templateEditor = screen.getByRole('textbox', { name: 'Proposed Judge Template' });
    const editedTemplate =
      'Judge prompt\nJudging Guidelines:\n- User added guideline\n\nScoring rubric:';
    fireEvent.change(templateEditor, { target: { value: editedTemplate } });
    expect(within(preview).getByText('- - Base guideline').style.backgroundColor).toBe(
      'var(--red-3)'
    );
    expect(within(preview).getByText('+ - User added guideline').style.backgroundColor).toBe(
      'var(--green-3)'
    );
    fireEvent.click(screen.getByRole('button', { name: 'Accept and run' }));

    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining('/judge-templates/template-1'),
        expect.objectContaining({
          method: 'PUT',
          body: JSON.stringify({ content: editedTemplate }),
        })
      )
    );
    const generationRequest = fetchMock.mock.calls.find(([input]) =>
      String(input).includes('/judge-runs/run-1/improve-template')
    );
    expect(generationRequest?.[1]).toEqual(
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ judgeTemplateId: 'template-1' }),
      })
    );
    await waitFor(() =>
      expect(screen.queryByRole('dialog', { name: 'Improve the Judge' })).not.toBeInTheDocument()
    );
    expect(rerunTemplate).toHaveBeenCalledOnce();
  });

  it('cancels a generated improvement without saving the template', async () => {
    const fetchMock = vi.fn(async (_input: RequestInfo | URL, init?: RequestInit) => {
      if (init?.method === 'POST') {
        return {
          ok: true,
          status: 200,
          json: async () => ({
            guidelineSummary: 'A proposed guideline.',
            originalTemplateContent: 'Draft original template',
            proposedTemplateContent: 'Draft template',
          }),
        } as Response;
      }
      return {
        ok: true,
        status: 200,
        json: async () => ({ judgedTraceFeedbacks: [{ traceId: 'trace-1' }] }),
      } as Response;
    });
    renderDetails({ evaluating: true }, { ok: false, status: 404 }, fetchMock as typeof fetch);

    fireEvent.click(await screen.findByRole('button', { name: /Improve the Judge/ }));
    await screen.findByRole('textbox', { name: 'Proposed Judge Template' });
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    await waitFor(() =>
      expect(screen.queryByRole('dialog', { name: 'Improve the Judge' })).not.toBeInTheDocument()
    );
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false);
  });

  it('shows a loading message while results are null', () => {
    renderDetails({ results: null });
    expect(screen.getByText('Loading results…')).toBeInTheDocument();
  });

  it('shows a loading message while results are being fetched', () => {
    renderDetails({ resultsLoading: true });
    expect(screen.getByText('Loading results…')).toBeInTheDocument();
    expect(screen.queryByText('trace-1')).not.toBeInTheDocument();
  });

  it('shows an empty message when the judge returned no results', () => {
    renderDetails({ results: [] });
    expect(screen.getByText('This judge run contains no judged traces.')).toBeInTheDocument();
  });

  it('switches to the raw JSON view', () => {
    renderDetails();
    fireEvent.click(screen.getByRole('radio', { name: 'JSON' }));
    expect(screen.getByText(/"judgeRunId": "run-1"/)).toBeInTheDocument();
    expect(screen.queryByText('Looks right')).not.toBeInTheDocument();
  });

  it('calls onBack from the back button', () => {
    const { onBack } = renderDetails();
    fireEvent.click(screen.getByRole('button', { name: /All judge runs/ }));
    expect(onBack).toHaveBeenCalledTimes(1);
  });

  describe('copy', () => {
    it('is disabled until results are available', () => {
      renderDetails({ results: null });
      expect(screen.getByRole('button', { name: /Copy/ })).toBeDisabled();
    });

    it('copies the raw JSON and shows a confirmation', async () => {
      const writeText = vi.fn().mockResolvedValue(undefined);
      Object.defineProperty(navigator, 'clipboard', {
        value: { writeText },
        configurable: true,
      });
      renderDetails();

      fireEvent.click(screen.getByRole('button', { name: /Copy/ }));

      await waitFor(() =>
        expect(writeText).toHaveBeenCalledWith(
          JSON.stringify({ judgeRunId: 'run-1', results }, null, 2)
        )
      );
      expect(await screen.findByRole('button', { name: /Copied/ })).toBeInTheDocument();
    });

    it('does not show a confirmation when the clipboard is unavailable', async () => {
      const writeText = vi.fn().mockRejectedValue(new Error('denied'));
      Object.defineProperty(navigator, 'clipboard', {
        value: { writeText },
        configurable: true,
      });
      renderDetails();

      fireEvent.click(screen.getByRole('button', { name: /Copy/ }));

      await waitFor(() => expect(writeText).toHaveBeenCalled());
      expect(screen.queryByRole('button', { name: /Copied/ })).not.toBeInTheDocument();
    });
  });

  it('shows average consistency, inconsistent results and average confidence when the run has them', () => {
    renderDetails({ run: { ...run, averageConsistency: 0.867, inconsistentCount: 1, averageConfidence: 0.834 } });
    expect(statValue('Average consistency')).toBe('87%');
    expect(statValue('Inconsistent results')).toBe('1');
    expect(statValue('Average confidence')).toBe('83%');
  });

  it('hides the metric stats for runs judged before they were measured', () => {
    renderDetails();
    expect(screen.queryByText('Average consistency')).not.toBeInTheDocument();
    expect(screen.queryByText('Average confidence')).not.toBeInTheDocument();
  });
});
