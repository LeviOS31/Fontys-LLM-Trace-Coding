import '@testing-library/jest-dom/vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { AxialCode } from '../../../../shared/types/axialCode';
import { generateNegativeExampleDraft } from '../../../../shared/api/axialCode';
import NegativeExampleReview from '../NegativeExampleReview';

vi.mock('../../../../shared/api/axialCode', () => ({
  generateNegativeExampleDraft: vi.fn(),
}));

const realCandidate: AxialCode = {
  axialCodeId: 'code-1',
  label: 'Clear formatting',
  description: 'Organizes an answer with headings or bullets.',
  judgeGuidelines: 'Mark false when the response is unstructured.',
  positiveExampleTrace: 'User: Explain it\nAssistant: ## Plan\n- Step 1',
  negativeExampleTrace: 'User: Explain it\nAssistant: **Here is a short answer.**',
  traceIds: ['trace-1'],
};

describe('NegativeExampleReview', () => {
  beforeEach(() => {
    vi.mocked(generateNegativeExampleDraft).mockReset();
  });

  it('lets the user accept a suggested real trace and add its reasoning', () => {
    const onComplete = vi.fn();
    render(
      <NegativeExampleReview
        mode="create"
        projectId="project-1"
        projectVersionId="version-1"
        axialCodes={[realCandidate]}
        isSaving={false}
        onComplete={onComplete}
      />
    );

    expect(screen.getByText('Suggested real trace')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Clear formatting' })).toBeInTheDocument();
    expect(
      screen.queryByText('Mark false when the response is unstructured.')
    ).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Use this example' }));
    expect(generateNegativeExampleDraft).not.toHaveBeenCalled();
    fireEvent.change(screen.getByRole('textbox', { name: 'Negative example reasoning' }), {
      target: { value: 'The answer is relevant but lacks the requested structure.' },
    });
    fireEvent.click(screen.getByRole('button', { name: 'Save and continue' }));

    expect(onComplete).toHaveBeenCalledWith([
      expect.objectContaining({
        negativeExampleTrace: realCandidate.negativeExampleTrace,
        negativeExampleReasoning: 'The answer is relevant but lacks the requested structure.',
      }),
    ]);
  });

  it('generates a draft on request when no real trace candidate exists', async () => {
    vi.mocked(generateNegativeExampleDraft).mockResolvedValue({
      trace: 'User: Explain it\nAssistant: I do not know.',
      reasoning: 'The assistant gives no structured explanation.',
    });
    render(
      <NegativeExampleReview
        mode="create"
        projectId="project-1"
        projectVersionId="version-1"
        axialCodes={[{ ...realCandidate, negativeExampleTrace: null }]}
        isSaving={false}
        onComplete={vi.fn()}
      />
    );

    expect(screen.getByText(/No negative example for this code yet/)).toBeInTheDocument();
    expect(generateNegativeExampleDraft).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Generate a draft' }));

    expect(await screen.findByText('Generated draft')).toBeInTheDocument();
    expect(generateNegativeExampleDraft).toHaveBeenCalledOnce();
  });

  it('allows continuing without examples and clears unreviewed suggestions', () => {
    const secondCode: AxialCode = {
      ...realCandidate,
      axialCodeId: 'code-2',
      label: 'Concise answers',
      negativeExampleTrace: 'User: Explain it\nAssistant: A very long response.',
    };
    const onComplete = vi.fn();
    render(
      <NegativeExampleReview
        mode="create"
        projectId="project-1"
        projectVersionId="version-1"
        axialCodes={[realCandidate, secondCode]}
        isSaving={false}
        onComplete={onComplete}
      />
    );

    fireEvent.click(screen.getByRole('button', { name: 'Continue without examples' }));

    expect(onComplete).toHaveBeenCalledWith(
      expect.arrayContaining([
        expect.objectContaining({ negativeExampleTrace: '', negativeExampleReasoning: '' }),
        expect.objectContaining({ negativeExampleTrace: '', negativeExampleReasoning: '' }),
      ])
    );
  });
});
