import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import TraceCollectionSelect from '../TraceCollectionSelect';

const { deleteJudgeTraceCollection, getTraceCollections, importJudgeTraceCollection } = vi.hoisted(
  () => ({
    deleteJudgeTraceCollection: vi.fn(),
    getTraceCollections: vi.fn(),
    importJudgeTraceCollection: vi.fn(),
  })
);

vi.mock('../../../../shared/api/traces', () => ({
  deleteJudgeTraceCollection,
  getTraceCollections,
  importJudgeTraceCollection,
}));

afterEach(() => {
  cleanup();
  vi.clearAllMocks();
});

describe('TraceCollectionSelect', () => {
  it('uploads and selects a Judge-only trace collection', async () => {
    getTraceCollections.mockResolvedValue([
      { traceCollectionId: 'existing-collection', name: 'Existing traces', tracersCount: 1 },
    ]);
    importJudgeTraceCollection.mockResolvedValue({
      traceCollectionId: 'collection-1',
      name: 'Judge traces - traces.jsonl',
      projectVersionId: 'version-1',
      createdAt: '2026-12-14T00:00:00Z',
    });
    const onChange = vi.fn();
    const onReviewUploadedTraces = vi.fn();

    const { container } = render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={onChange}
          onReviewUploadedTraces={onReviewUploadedTraces}
          uploadOnly
        />
      </Theme>
    );

    const file = new File(['{}'], 'traces.jsonl', { type: 'application/json' });
    fireEvent.change(container.querySelector('input[type="file"]')!, {
      target: { files: [file] },
    });

    await waitFor(() => {
      expect(getTraceCollections).toHaveBeenCalledWith('project-1', 'version-1', true, true);
    });
    await waitFor(() => {
      expect(importJudgeTraceCollection).toHaveBeenCalledWith({
        projectId: 'project-1',
        projectVersionId: 'version-1',
        name: 'Judge traces - traces.jsonl',
        file,
      });
    });
    expect(onChange).toHaveBeenCalledWith(['collection-1']);
    expect(
      await screen.findByText('Using saved Judge trace file: Judge traces - traces.jsonl')
    ).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Judge uploaded traces' }));
    expect(onReviewUploadedTraces).toHaveBeenCalledOnce();
  });

  it('does not show Judge-only uploads when disabled', () => {
    getTraceCollections.mockResolvedValue([]);

    render(
      <Theme>
        <TraceCollectionSelect projectId="project-1" versionId="version-1" onChange={vi.fn()} />
      </Theme>
    );

    expect(screen.queryByRole('button', { name: 'Upload trace file' })).not.toBeInTheDocument();
  });

  it('reuses the latest Judge-only upload without showing the trace collection dropdown', async () => {
    getTraceCollections.mockResolvedValue([
      {
        traceCollectionId: 'latest-collection',
        name: 'Latest upload',
        tracersCount: 2,
        isJudgeOnly: true,
      },
      {
        traceCollectionId: 'older-collection',
        name: 'Older upload',
        tracersCount: 1,
        isJudgeOnly: true,
      },
    ]);
    const onChange = vi.fn();

    render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={onChange}
          uploadOnly
        />
      </Theme>
    );

    await waitFor(() => {
      expect(getTraceCollections).toHaveBeenCalledWith('project-1', 'version-1', true, true);
    });
    expect(
      await screen.findByText('Using saved Judge trace file: Latest upload')
    ).toBeInTheDocument();
    expect(onChange).toHaveBeenCalledWith(['latest-collection']);
    expect(
      screen.queryByRole('button', { name: 'Select trace collections' })
    ).not.toBeInTheDocument();
  });

  it('asks for an upload when there are no saved Judge-only traces', async () => {
    getTraceCollections.mockResolvedValue([]);

    render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={vi.fn()}
          uploadOnly
        />
      </Theme>
    );

    expect(
      await screen.findByText('Upload a trace file to test the selected templates.')
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Upload trace file' })).toBeInTheDocument();
  });

  it('does not mistake an ordinary trace collection for a saved Judge upload', async () => {
    getTraceCollections.mockResolvedValue([
      { traceCollectionId: 'ordinary-collection', name: 'Traces-export', tracersCount: 6 },
    ]);

    render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={vi.fn()}
          uploadOnly
        />
      </Theme>
    );

    expect(
      await screen.findByText('Upload a trace file to test the selected templates.')
    ).toBeInTheDocument();
    expect(screen.queryByText(/Using saved Judge trace file/)).not.toBeInTheDocument();
  });

  it('deletes the saved Judge file and returns to the upload prompt', async () => {
    getTraceCollections.mockResolvedValue([
      {
        traceCollectionId: 'judge-collection',
        name: 'Judge traces',
        tracersCount: 2,
        isJudgeOnly: true,
      },
    ]);
    deleteJudgeTraceCollection.mockResolvedValue(undefined);
    const onChange = vi.fn();

    render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={onChange}
          uploadOnly
        />
      </Theme>
    );

    const uploadButton = screen.getByRole('button', { name: 'Upload trace file' });
    const deleteButton = await screen.findByRole('button', { name: 'Delete saved file' });
    expect(uploadButton.parentElement).toBe(deleteButton.parentElement);

    fireEvent.click(deleteButton);
    fireEvent.click(screen.getByRole('button', { name: 'Delete file' }));

    await waitFor(() => {
      expect(deleteJudgeTraceCollection).toHaveBeenCalledWith(
        'project-1',
        'version-1',
        'judge-collection'
      );
      expect(
        screen.getByText('Upload a trace file to test the selected templates.')
      ).toBeInTheDocument();
    });
    expect(onChange).toHaveBeenLastCalledWith([]);
  });

  it('keeps the saved Judge file and reports an error when deletion fails', async () => {
    getTraceCollections.mockResolvedValue([
      {
        traceCollectionId: 'judge-collection',
        name: 'Judge traces',
        tracersCount: 2,
        isJudgeOnly: true,
      },
    ]);
    deleteJudgeTraceCollection.mockRejectedValue(new Error('Could not delete trace file'));

    render(
      <Theme>
        <TraceCollectionSelect
          projectId="project-1"
          versionId="version-1"
          onChange={vi.fn()}
          uploadOnly
        />
      </Theme>
    );

    fireEvent.click(await screen.findByRole('button', { name: 'Delete saved file' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete file' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not delete trace file');
    expect(screen.getByText('Using saved Judge trace file: Judge traces')).toBeInTheDocument();
  });
});
