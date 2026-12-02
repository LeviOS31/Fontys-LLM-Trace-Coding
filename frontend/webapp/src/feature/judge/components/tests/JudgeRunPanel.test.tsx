import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { JudgeTemplate, RunError } from '../../hooks/judgeUtils';
import RunJudgePanel from '../JudgeRunPanel';

vi.mock('../JudgeTemplateSelect.tsx', () => ({
  default: ({ onChange }: { onChange: (ids: string[]) => void }) => (
    <button type="button" onClick={() => onChange(['t1', 't2'])}>
      Pick templates
    </button>
  ),
}));

vi.mock('../TraceCollectionSelect.tsx', () => ({
  default: ({ onChange }: { onChange: (ids: string[]) => void }) => (
    <button type="button" onClick={() => onChange(['c1', 'c2'])}>
      Pick collections
    </button>
  ),
}));

afterEach(cleanup);

const templates: JudgeTemplate[] = [
  { id: 't1', axialCodeId: 'a1', name: 'Reliability', isDeprecated: false, description: 'd1', template: 'prompt 1' },
];

type Overrides = Partial<React.ComponentProps<typeof RunJudgePanel>>;

function renderPanel(overrides: Overrides = {}) {
  const props = {
    mode: 'testing' as const,
    onModeChange: vi.fn(),
    templates,
    selectedTemplates: [] as JudgeTemplate[],
    onEditTemplate: vi.fn(),
    onTemplateChange: vi.fn(),
    rawdatas: [],
    onRawDataChange: vi.fn(),
    onCollectionChange: vi.fn(),
    onRun: vi.fn(),
    canRun: true,
    loading: false,
    error: null as RunError | null,
    checkConsistency: false,
    onCheckConsistencyChange: vi.fn(),
    ...overrides,
  };
  const view = render(
    <Theme>
      <RunJudgePanel {...props} />
    </Theme>
  );
  return { ...props, ...view };
}

describe('RunJudgePanel', () => {
  it('forwards template changes from the selector', () => {
    const { onTemplateChange } = renderPanel();
    fireEvent.click(screen.getByRole('button', { name: 'Pick templates' }));
    expect(onTemplateChange).toHaveBeenCalledWith(['t1', 't2']);
  });

  it('forwards trace collection changes from the selector', () => {
    const { onCollectionChange } = renderPanel();
    fireEvent.click(screen.getByRole('button', { name: 'Pick collections' }));
    expect(onCollectionChange).toHaveBeenCalledWith(['c1', 'c2']);
  });

  it('runs the judge when the form is submitted and running is allowed', () => {
    const { onRun } = renderPanel();
    fireEvent.click(screen.getByRole('button', { name: 'Run judge' }));
    expect(onRun).toHaveBeenCalledTimes(1);
  });

  it('disables the run button and ignores submits when running is not allowed', () => {
    const { onRun, container } = renderPanel({ canRun: false });
    expect(screen.getByRole('button', { name: 'Run judge' })).toBeDisabled();
    fireEvent.submit(container.querySelector('form')!);
    expect(onRun).not.toHaveBeenCalled();
  });

  it('shows the running label while loading', () => {
    renderPanel({ loading: true, canRun: false });
    expect(screen.getByRole('button', { name: 'Running judge' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Run judge' })).not.toBeInTheDocument();
  });

  it('does not render an error callout without an error', () => {
    renderPanel();
    expect(screen.queryByText('Request failed (500).')).not.toBeInTheDocument();
  });

  it('shows the error message and the raw response', () => {
    renderPanel({ error: { message: 'Request failed (500).', raw: '{"detail":"boom"}' } });
    expect(screen.getByText('Request failed (500).')).toBeInTheDocument();
    expect(screen.getByText('{"detail":"boom"}')).toBeInTheDocument();
  });

  it('shows a preview of the selected templates in testing mode', () => {
  renderPanel({ selectedTemplates: templates });
  expect(screen.getByText('Reliability')).toBeInTheDocument();
});

it('opens the editor for a template via its Edit button', () => {
  const { onEditTemplate } = renderPanel({ selectedTemplates: templates });
  fireEvent.click(screen.getByRole('button', { name: /edit/i }));
  expect(onEditTemplate).toHaveBeenCalledWith('t1');
});

it('does not show the template preview in evaluation mode', () => {
  renderPanel({ mode: 'run', selectedTemplates: templates });
  expect(screen.queryByRole('button', { name: /edit/i })).not.toBeInTheDocument();
});

it('offers the consistency check in testing mode', () => {
  const { onCheckConsistencyChange } = renderPanel();
  fireEvent.click(screen.getByRole('checkbox', { name: /Check consistency \(judge each trace 5×\)/ }));
  expect(onCheckConsistencyChange).toHaveBeenCalledWith(true);
});

it('shows the consistency check as ticked when it is on', () => {
  renderPanel({ checkConsistency: true });
  expect(screen.getByRole('checkbox', { name: /Check consistency/ })).toBeChecked();
});

it('does not offer the consistency check in evaluation mode', () => {
  renderPanel({ mode: 'run' });
  expect(screen.queryByRole('checkbox', { name: /Check consistency/ })).not.toBeInTheDocument();
});
});
