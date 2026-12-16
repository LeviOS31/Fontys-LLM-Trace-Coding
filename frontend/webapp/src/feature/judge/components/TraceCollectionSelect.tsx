import { useEffect, useMemo, useRef, useState } from 'react';
import {
  AlertDialog,
  Button,
  Checkbox,
  Flex,
  Popover,
  Spinner,
  Text,
  TextField,
} from '@radix-ui/themes';
import { ChevronDown, Search, Trash2, Upload } from 'lucide-react';
import {
  deleteJudgeTraceCollection,
  getTraceCollections,
  importJudgeTraceCollection,
} from '../../../shared/api/traces';

type TraceCollection = {
  traceCollectionId: string;
  name: string;
  tracersCount?: number;
  isJudgeOnly?: boolean;
};

type Props = {
  projectId?: string;
  versionId?: string;
  onChange: (ids: string[]) => void;
  uploadOnly?: boolean;
  onReviewUploadedTraces?: () => void;
};

export default function TraceCollectionSelect({
  projectId,
  versionId,
  onChange,
  uploadOnly = false,
  onReviewUploadedTraces,
}: Props) {
  const [collections, setCollections] = useState<TraceCollection[]>([]);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [search, setSearch] = useState('');
  const [open, setOpen] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);
  const [deleteDialogOpen, setDeleteDialogOpen] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const [loadingSavedCollections, setLoadingSavedCollections] = useState(uploadOnly);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const uploadedCollectionRef = useRef<{ versionId: string; id: string } | null>(null);

  useEffect(() => {
    if (!projectId || !versionId) return;
    let active = true;
    setCollections([]);
    if (uploadOnly) {
      setLoadingSavedCollections(true);
      setSelectedIds([]);
      onChange([]);
    }
    getTraceCollections(projectId, versionId, uploadOnly, uploadOnly)
      .then((items) => {
        if (active) {
          setUploadError(null);
          const availableCollections = uploadOnly
            ? items.filter((item) => item.isJudgeOnly === true)
            : items;
          setLoadingSavedCollections(false);
          setCollections((current) => [
            ...availableCollections,
            ...current.filter(
              (collection) =>
                !availableCollections.some(
                  (item) => item.traceCollectionId === collection.traceCollectionId
                )
            ),
          ]);
          if (uploadOnly) {
            const uploadedForVersion =
              uploadedCollectionRef.current?.versionId === versionId
                ? uploadedCollectionRef.current.id
                : null;
            const selectedId = uploadedForVersion ?? availableCollections[0]?.traceCollectionId;
            setSelectedIds(selectedId ? [selectedId] : []);
            onChange(selectedId ? [selectedId] : []);
          }
        }
      })
      .catch((error: unknown) => {
        if (active) {
          setLoadingSavedCollections(false);
          setUploadError(error instanceof Error ? error.message : String(error));
        }
      });
    return () => {
      active = false;
    };
  }, [projectId, versionId, uploadOnly, onChange]);

  const filteredCollections = useMemo(() => {
    const query = search.trim().toLowerCase();
    if (!query) return collections;
    return collections.filter((c) => c.name.toLowerCase().includes(query));
  }, [collections, search]);

  const isFiltering = search.trim().length > 0;

  // Only collections with tracers > 0 are selectable
  const selectableFiltered = useMemo(
    () => filteredCollections.filter((c) => c.tracersCount !== 0),
    [filteredCollections]
  );

  const filteredSelectedCount = selectableFiltered.filter((c) =>
    selectedIds.includes(c.traceCollectionId)
  ).length;

  const allFilteredSelected =
    selectableFiltered.length > 0 && filteredSelectedCount === selectableFiltered.length;
  const someFilteredSelected = filteredSelectedCount > 0 && !allFilteredSelected;

  function update(ids: string[]) {
    setSelectedIds(ids);
    onChange(ids);
  }

  async function handleFileChange(event: React.ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file || !projectId || !versionId) return;

    setUploading(true);
    setUploadError(null);
    try {
      const imported = await importJudgeTraceCollection({
        projectId,
        projectVersionId: versionId,
        name: `Judge traces - ${file.name}`,
        file,
      });
      uploadedCollectionRef.current = { versionId, id: imported.traceCollectionId };
      setCollections([
        {
          traceCollectionId: imported.traceCollectionId,
          name: imported.name,
          isJudgeOnly: true,
        },
      ]);
      update([imported.traceCollectionId]);
    } catch (error) {
      setUploadError(error instanceof Error ? error.message : String(error));
    } finally {
      setUploading(false);
    }
  }

  async function handleDeleteFile() {
    const collectionId = selectedIds[0];
    if (!collectionId || !projectId || !versionId) return;

    setDeleting(true);
    setDeleteError(null);
    try {
      await deleteJudgeTraceCollection(projectId, versionId, collectionId);
      uploadedCollectionRef.current = null;
      setCollections([]);
      update([]);
      setDeleteDialogOpen(false);
    } catch (error) {
      setDeleteError(error instanceof Error ? error.message : String(error));
    } finally {
      setDeleting(false);
    }
  }

  function toggleCollection(id: string, checked: boolean) {
    update(checked ? [...selectedIds, id] : selectedIds.filter((selectedId) => selectedId !== id));
  }

  function toggleAllFiltered(checked: boolean) {
    const visibleSelectableIds = selectableFiltered.map((c) => c.traceCollectionId);
    if (checked) {
      update([...new Set([...selectedIds, ...visibleSelectableIds])]);
    } else {
      update(selectedIds.filter((id) => !visibleSelectableIds.includes(id)));
    }
  }

  function handleOpenChange(nextOpen: boolean) {
    setOpen(nextOpen);
    if (!nextOpen) setSearch('');
  }

  const triggerLabel =
    selectedIds.length === 0
      ? 'Select trace collections'
      : selectedIds.length === 1
        ? (collections.find((c) => c.traceCollectionId === selectedIds[0])?.name ?? '1 selected')
        : `${selectedIds.length} collections selected`;

  return (
    <Flex
      align={uploadOnly ? 'center' : 'start'}
      gap="2"
      direction="column"
      style={{ width: '100%', pointerEvents: 'none' }}
    >
      {!uploadOnly && (
        <>
          <div
            style={{
              width: 'calc(50% - var(--space-3))',
              textAlign: 'center',
              pointerEvents: 'auto',
            }}
          >
            <Text size="5" weight="bold">
              Trace collections:
            </Text>
          </div>

          <div style={{ width: 'calc(50% - var(--space-3))', pointerEvents: 'auto' }}>
            <Popover.Root open={open} onOpenChange={handleOpenChange}>
              <Popover.Trigger>
                <Button
                  variant="surface"
                  color="gray"
                  style={{ width: '100%', justifyContent: 'space-between' }}
                >
                  <span>{triggerLabel}</span>
                  <ChevronDown
                    size={16}
                    aria-hidden
                    style={{
                      transform: open ? 'rotate(180deg)' : 'rotate(0deg)',
                      transition: 'transform 150ms ease',
                    }}
                  />
                </Button>
              </Popover.Trigger>

              <Popover.Content
                style={{
                  width: 'var(--radix-popover-trigger-width)',
                  padding: 0,
                }}
              >
                <div
                  style={{
                    padding: 'var(--space-2)',
                    borderBottom: '1px solid var(--gray-5)',
                  }}
                >
                  <TextField.Root
                    placeholder="Search collections…"
                    value={search}
                    onChange={(e) => setSearch(e.target.value)}
                    aria-label="Search collections"
                  >
                    <TextField.Slot>
                      <Search height="16" width="16" />
                    </TextField.Slot>
                  </TextField.Root>
                </div>

                {filteredCollections.length > 0 && (
                  <Text
                    as="label"
                    size="2"
                    weight="medium"
                    style={{
                      display: 'flex',
                      justifyContent: 'space-between',
                      alignItems: 'center',
                      padding: 'var(--space-2) var(--space-3)',
                      borderBottom: '1px solid var(--gray-5)',
                      cursor: selectableFiltered.length > 0 ? 'pointer' : 'not-allowed',
                    }}
                  >
                    {isFiltering ? 'Select all results' : 'Select all'}
                    <Checkbox
                      disabled={selectableFiltered.length === 0}
                      checked={
                        allFilteredSelected ? true : someFilteredSelected ? 'indeterminate' : false
                      }
                      onCheckedChange={(checked) => toggleAllFiltered(checked === true)}
                    />
                  </Text>
                )}

                <div style={{ maxHeight: '200px', overflowY: 'auto' }}>
                  {filteredCollections.length === 0 ? (
                    <Text
                      as="p"
                      size="2"
                      color="gray"
                      style={{
                        margin: 0,
                        padding: 'var(--space-3)',
                        textAlign: 'center',
                      }}
                    >
                      No collections match "{search.trim()}"
                    </Text>
                  ) : (
                    filteredCollections.map((c, index) => {
                      const isDisabled = c.tracersCount === 0;
                      return (
                        <Text
                          as="label"
                          size="2"
                          key={c.traceCollectionId}
                          style={{
                            display: 'flex',
                            justifyContent: 'space-between',
                            alignItems: 'center',
                            padding: 'var(--space-2) var(--space-3)',
                            background: index % 2 === 0 ? 'var(--gray-3)' : 'transparent',
                            cursor: isDisabled ? 'not-allowed' : 'pointer',
                            opacity: isDisabled ? 0.6 : 1,
                          }}
                        >
                          {c.tracersCount === undefined ? c.name : `${c.name} (${c.tracersCount})`}
                          <Checkbox
                            disabled={isDisabled}
                            checked={selectedIds.includes(c.traceCollectionId)}
                            onCheckedChange={(checked) =>
                              toggleCollection(c.traceCollectionId, checked === true)
                            }
                          />
                        </Text>
                      );
                    })
                  )}
                </div>
              </Popover.Content>
            </Popover.Root>
          </div>
        </>
      )}
      {uploadOnly && (
        <Text size="2" color="gray" style={{ textAlign: 'center' }}>
          {loadingSavedCollections
            ? 'Checking for saved Judge trace files…'
            : selectedIds.length > 0
              ? `Using saved Judge trace file: ${collections.find((collection) => collection.traceCollectionId === selectedIds[0])?.name ?? ''}`
              : 'Upload a trace file to test the selected templates.'}
        </Text>
      )}
      {uploadOnly && (
        <Flex
          align="center"
          justify={uploadOnly ? 'center' : undefined}
          gap="2"
          wrap="wrap"
          style={{ pointerEvents: 'auto' }}
        >
          <input
            ref={fileInputRef}
            type="file"
            accept=".json,.jsonl,application/json"
            aria-label="Upload trace file for Judge evaluation"
            hidden
            onChange={handleFileChange}
          />
          <Button
            type="button"
            variant="soft"
            color="blue"
            disabled={uploading || deleting || !projectId || !versionId}
            onClick={() => fileInputRef.current?.click()}
          >
            {uploading ? <Spinner /> : <Upload size={16} />}
            {uploading ? 'Uploading trace file' : 'Upload trace file'}
          </Button>
          {selectedIds.length > 0 && (
            <AlertDialog.Root
              open={deleteDialogOpen}
              onOpenChange={(isOpen) => {
                setDeleteDialogOpen(isOpen);
                if (isOpen) setDeleteError(null);
              }}
            >
              <AlertDialog.Trigger>
                <Button type="button" variant="soft" color="red" disabled={uploading || deleting}>
                  <Trash2 size={16} />
                  Delete saved file
                </Button>
              </AlertDialog.Trigger>
              <AlertDialog.Content maxWidth="450px">
                <AlertDialog.Title>Delete saved Judge trace file?</AlertDialog.Title>
                <AlertDialog.Description size="2">
                  This permanently deletes the saved trace data for this version. You can upload it
                  again later.
                </AlertDialog.Description>
                {deleteError && (
                  <Text size="2" color="red" role="alert" mt="3">
                    {deleteError}
                  </Text>
                )}
                <Flex gap="3" mt="4" justify="end">
                  <AlertDialog.Cancel>
                    <Button type="button" variant="soft" color="gray" disabled={deleting}>
                      Cancel
                    </Button>
                  </AlertDialog.Cancel>
                  <Button
                    type="button"
                    variant="solid"
                    color="red"
                    disabled={deleting}
                    onClick={() => void handleDeleteFile()}
                  >
                    {deleting ? <Spinner /> : <Trash2 size={16} />}
                    {deleting ? 'Deleting file' : 'Delete file'}
                  </Button>
                </Flex>
              </AlertDialog.Content>
            </AlertDialog.Root>
          )}
          {selectedIds.length > 0 && onReviewUploadedTraces && (
            <Button type="button" variant="soft" color="blue" onClick={onReviewUploadedTraces}>
              Judge uploaded traces
            </Button>
          )}
          <Text size="1" color="gray">
            Uploading another file replaces this one.
          </Text>
        </Flex>
      )}
      {uploadOnly && uploadError && (
        <Text size="1" color="red" role="alert">
          {uploadError}
        </Text>
      )}
    </Flex>
  );
}
