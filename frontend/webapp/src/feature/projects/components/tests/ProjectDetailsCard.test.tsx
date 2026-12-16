import '@testing-library/jest-dom/vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { Project } from '../../../../shared/types/project';
import ProjectDetailsCard from '../ProjectDetailsCard';

const { useGetProject, mutate } = vi.hoisted(() => ({
  useGetProject: vi.fn(),
  mutate: vi.fn(),
}));
vi.mock('../../hooks/useGetProject.ts', () => ({ useGetProject }));
vi.mock('../../hooks/useEditProject.ts', () => ({
  useEditProject: () => ({ mutate, isPending: false, isError: false }),
}));

const project: Project = {
  projectId: 'project-1',
  userId: 'user-1',
  name: 'Research project',
  description: 'Evaluating interviews',
  outputSafetyReviewEnabled: false,
  versions: [],
  assessmentCriteria: [],
};

describe('ProjectDetailsCard', () => {
  beforeEach(() => {
    mutate.mockReset();
  });

  it('shows project name and description', () => {
    useGetProject.mockReturnValue({ data: project, isLoading: false });
    render(<ProjectDetailsCard projectId="project-1" />);

    expect(screen.getByText('Details')).toBeInTheDocument();
    expect(screen.getByText('Research project')).toBeInTheDocument();
    expect(screen.getByText('Evaluating interviews')).toBeInTheDocument();
  });

  it('shows the safety review as off by default and enables it for this project', () => {
    useGetProject.mockReturnValue({ data: project, isLoading: false });
    render(<ProjectDetailsCard projectId="project-1" />);

    const safetyReviewSwitch = screen.getByRole('switch', {
      name: 'Run additional safety reviews',
    });
    expect(safetyReviewSwitch).not.toBeChecked();
    expect(
      screen.getByText('Off by default. No extra review requests are made.')
    ).toBeInTheDocument();

    fireEvent.click(safetyReviewSwitch);

    expect(mutate).toHaveBeenCalledWith({
      projectId: 'project-1',
      name: 'Research project',
      description: 'Evaluating interviews',
      outputSafetyReviewEnabled: true,
    });
  });

  it('shows fallback text when project details are missing', () => {
    useGetProject.mockReturnValue({ data: undefined, isLoading: false });
    render(<ProjectDetailsCard projectId="missing" />);

    expect(screen.getByText('Unnamed project')).toBeInTheDocument();
    expect(screen.getByText('No description yet.')).toBeInTheDocument();
  });

  it('edits the project name and keeps the other settings', () => {
    useGetProject.mockReturnValue({ data: project, isLoading: false });
    render(<ProjectDetailsCard projectId="project-1" />);

    fireEvent.click(screen.getByRole('button', { name: /edit/i }));
    const save = screen.getByRole('button', { name: 'Save' });
    expect(save).toBeDisabled();

    fireEvent.change(screen.getByLabelText('Project name'), { target: { value: 'New name' } });
    expect(save).toBeEnabled();
    fireEvent.click(save);

    expect(mutate).toHaveBeenCalledWith(
      {
        projectId: 'project-1',
        name: 'New name',
        description: 'Evaluating interviews',
        outputSafetyReviewEnabled: false,
      },
      expect.objectContaining({ onSuccess: expect.any(Function) })
    );
  });

  it('discards changes on cancel', () => {
    useGetProject.mockReturnValue({ data: project, isLoading: false });
    render(<ProjectDetailsCard projectId="project-1" />);

    fireEvent.click(screen.getByRole('button', { name: /edit/i }));
    fireEvent.change(screen.getByLabelText('Project name'), { target: { value: 'New name' } });
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(mutate).not.toHaveBeenCalled();
    expect(screen.getByText('Research project')).toBeInTheDocument();
  });
});