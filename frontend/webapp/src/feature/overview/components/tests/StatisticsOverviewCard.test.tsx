import '@testing-library/jest-dom/vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { ProjectVersionStatistics } from '../../../../shared/types/statistics.dto';
import StatisticsOverviewCard from '../StatisticsOverviewCard';

const { useVersionStatistics, navigate } = vi.hoisted(() => ({
  useVersionStatistics: vi.fn(),
  navigate: vi.fn(),
}));
vi.mock('../../hooks/useVersionStatistics.ts', () => ({ useVersionStatistics }));
vi.mock('react-router', async (importOriginal) => ({
  ...(await importOriginal<typeof import('react-router')>()),
  useNavigate: () => navigate,
}));
vi.mock('../../../../shared/components/AxialCodeDonutChart.tsx', () => ({
  default: ({
    codes,
    onSelect,
  }: {
    codes: { label: string }[];
    onSelect: (label: string) => void;
  }) => (
    <div data-testid="axial-code-donut">
      {codes.map((c) => (
        <button key={c.label} type="button" onClick={() => onSelect(c.label)}>
          {c.label}
        </button>
      ))}
    </div>
  ),
}));
vi.mock('../../../../shared/components/ObjectCounterBox.tsx', () => ({
  default: ({ label, value }: { label: string; value: string | number }) => (
    <div>
      {label}: {value}
    </div>
  ),
}));

const statistics: ProjectVersionStatistics = {
  versionTraceCount: 8,
  versionOpenCodeCount: 12,
  versionAxialCodeCount: 2,
  versionAxialCodes: [
    { label: 'Clarity', description: 'Clear communication', openCodeCount: 8 },
    { label: 'Empathy', description: 'Empathetic communication', openCodeCount: 4 },
  ],
};

describe('StatisticsOverviewCard', () => {
  beforeEach(() => {
    navigate.mockReset();
  });

  it('renders totals, average, largest code, and the chart', () => {
    useVersionStatistics.mockReturnValue({ data: statistics, isLoading: false });
    render(<StatisticsOverviewCard projectId="project-1" projectVersionId="version-1" />);

    expect(screen.getByText('Total Traces: 8')).toBeInTheDocument();
    expect(screen.getByText('Total Open codes: 12')).toBeInTheDocument();
    expect(screen.getByText('Total Axial codes: 2')).toBeInTheDocument();
    expect(screen.getByText('Avg open codes per axial code: 6.0')).toBeInTheDocument();
    expect(screen.getByText('Largest Axial Code: Clarity')).toBeInTheDocument();
    expect(screen.getByTestId('axial-code-donut')).toBeInTheDocument();
  });

  it('omits the chart when there are no axial codes', () => {
    useVersionStatistics.mockReturnValue({
      data: { ...statistics, versionAxialCodes: [] },
      isLoading: false,
    });
    render(<StatisticsOverviewCard projectId="project-1" projectVersionId="version-1" />);

    expect(screen.queryByTestId('axial-code-donut')).not.toBeInTheDocument();
    expect(screen.getByText('Largest Axial Code: —')).toBeInTheDocument();
    expect(screen.getByText('Avg open codes per axial code: 0')).toBeInTheDocument();
  });

  it('opens the axial code page with the clicked code', () => {
    useVersionStatistics.mockReturnValue({ data: statistics, isLoading: false });
    render(<StatisticsOverviewCard projectId="project-1" projectVersionId="version-1" />);

    fireEvent.click(screen.getByRole('button', { name: 'Empathy' }));

    expect(navigate).toHaveBeenCalledWith(
      '/projects/project-1/versions/version-1/axial-code?code=Empathy'
    );
  });
});