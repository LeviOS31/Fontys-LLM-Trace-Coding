import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { JudgeResult } from '../../hooks/judgeUtils';
import ResultCard from '../ResultCard';

afterEach(cleanup);

const base: JudgeResult = {
  traceId: 'trace-1',
  status: 'success',
  verdict: 'true',
  reasoning: 'The trace satisfies the criterion.',
  error: null,
  judgingTrace: true,
};

const renderCard = (
  overrides: Partial<JudgeResult> = {},
  onOpen = vi.fn(),
  isEvaluated = false
) => {
  render(
    <Theme>
      <ResultCard result={{ ...base, ...overrides }} onOpen={onOpen} isEvaluated={isEvaluated} />
    </Theme>
  );
  return onOpen;
};

describe('ResultCard', () => {
  it('shows the trace id, verdict, status and reasoning', () => {
    renderCard();
    expect(screen.getByText('trace-1')).toBeInTheDocument();
    expect(screen.getByText('Verdict: true')).toBeInTheDocument();
    expect(screen.getByText('success')).toBeInTheDocument();
    expect(screen.getByText('The trace satisfies the criterion.')).toBeInTheDocument();
  });

  it('shows an evaluated tag when feedback has been saved', () => {
    renderCard({}, vi.fn(), true);
    expect(screen.getByText('Evaluated')).toBeInTheDocument();
  });

  it('opens the trace content when the result card is clicked', () => {
    const onOpen = renderCard();
    fireEvent.click(screen.getByRole('button', { name: 'View LLM content for trace trace-1' }));
    expect(onOpen).toHaveBeenCalledOnce();
  });

  it('colours a true, successful verdict green', () => {
    renderCard();
    expect(screen.getByText('Verdict: true')).toHaveAttribute('data-accent-color', 'green');
    expect(screen.getByText('success')).toHaveAttribute('data-accent-color', 'green');
  });

  it('colours a false verdict red while the status stays green', () => {
    renderCard({ verdict: 'false' });
    expect(screen.getByText('Verdict: false')).toHaveAttribute('data-accent-color', 'red');
    expect(screen.getByText('success')).toHaveAttribute('data-accent-color', 'green');
  });

  it('shows a dash, the error and a red status for a failed trace', () => {
    renderCard({
      status: 'failed',
      verdict: null,
      reasoning: null,
      error: 'Model timed out',
    });
    expect(screen.getByText('Verdict: –')).toHaveAttribute('data-accent-color', 'red');
    expect(screen.getByText('failed')).toHaveAttribute('data-accent-color', 'red');
    expect(screen.getByText('Model timed out')).toBeInTheDocument();
  });

  it('omits the reasoning and error sections when they are empty', () => {
    renderCard({ reasoning: null, error: null });
    expect(screen.queryByText('The trace satisfies the criterion.')).not.toBeInTheDocument();
    expect(screen.queryByText('Model timed out')).not.toBeInTheDocument();
  });

  describe('metrics', () => {
    const run = (verdict: string | null, status = 'Success') => ({
      status,
      verdict,
      error: status === 'Success' ? null : 'LlmError',
    });
    const runs = (trueRuns: number, falseRuns: number, failedRuns = 0) => [
      ...Array.from({ length: trueRuns }, () => run('True')),
      ...Array.from({ length: falseRuns }, () => run('False')),
      ...Array.from({ length: failedRuns }, () => run(null, 'Error')),
    ];

    it('shows the consistency as the share of all runs that gave the verdict', () => {
      renderCard({ verdict: 'True', consistency: 0.97, runs: runs(97, 3) });
      expect(screen.getByText('Consistency: 97% (97/100)')).toHaveAttribute('data-accent-color', 'amber');
    });

    it('colours full agreement green and near coin flips red', () => {
      renderCard({ verdict: 'True', consistency: 1, runs: runs(100, 0) });
      expect(screen.getByText('Consistency: 100% (100/100)')).toHaveAttribute('data-accent-color', 'green');
      cleanup();
      renderCard({ verdict: 'True', consistency: 0.55, runs: runs(55, 45) });
      expect(screen.getByText('Consistency: 55% (55/100)')).toHaveAttribute('data-accent-color', 'red');
    });

    it('marks a tie', () => {
      renderCard({ verdict: 'True', consistency: 0.5, isTie: true, runs: runs(50, 50) });
      expect(screen.getByText('Consistency: 50% (tie)')).toBeInTheDocument();
    });

    it('summarises how the runs answered, including failures', () => {
      renderCard({ verdict: 'True', consistency: 0.9, runs: runs(90, 8, 2) });
      expect(screen.getByText('Runs: 90 true · 8 false · 2 failed')).toBeInTheDocument();
    });

    it.each([
      [0.95, 'Confidence: 95%'],
      [0.55, 'Confidence: 55%'],
    ])('shows confidence %s as %s in a neutral colour with an explanation', (confidence, text) => {
      renderCard({ confidence });
      const badge = screen.getByText(text);
      expect(badge).toHaveAttribute('data-accent-color', 'gray');
      expect(badge.getAttribute('title')).toBe(
        'How firmly the judge runs that agree with the verdict support it, read before the reasoning states its conclusion. Complements consistency (how many runs agree). Relative score, not a calibrated probability.'
      );
    });

    it('never shows the entropy', () => {
      renderCard({ confidence: 0.8 });
      expect(screen.queryByText(/Entropy/)).not.toBeInTheDocument();
    });

    it('hides the metrics on results judged before they were measured', () => {
      renderCard();
      expect(screen.queryByText(/Consistency/)).not.toBeInTheDocument();
      expect(screen.queryByText(/Confidence/)).not.toBeInTheDocument();
      expect(screen.queryByText(/Runs:/)).not.toBeInTheDocument();
    });
  });

  it('shows safety concerns from the automated review', () => {
    renderCard({
      safetyReview: {
        status: 'reviewed',
        flagged: true,
        concerns: ['The explanation uses a demeaning stereotype.'],
      },
    });

    expect(screen.getByText('Potential safety concerns flagged')).toBeInTheDocument();
    expect(screen.getByText('The explanation uses a demeaning stereotype.')).toBeInTheDocument();
  });

  it('makes an unavailable safety review explicit', () => {
    renderCard({
      safetyReview: {
        status: 'unavailable',
        flagged: false,
        concerns: [],
        message: 'Review manually.',
      },
    });

    expect(screen.getByText('Automated safety review unavailable')).toBeInTheDocument();
    expect(screen.getByText('Review manually.')).toBeInTheDocument();
  });
});
