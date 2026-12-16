import { useState } from 'react';
import {
  Button, Card, Flex, Heading, Separator, Skeleton, Switch, Text, TextArea, TextField,
} from '@radix-ui/themes';
import { Pencil } from 'lucide-react';
import { useGetProject } from '../hooks/useGetProject.ts';
import { useEditProject } from '../hooks/useEditProject.ts';

interface Props {
  readonly projectId: string;
}

export default function ProjectDetailsCard({ projectId }: Props) {
  const { data, isLoading } = useGetProject(projectId);
  const { mutate, isPending, isError } = useEditProject();
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');

  const startEdit = () => {
    setName(data?.name ?? '');
    setDescription(data?.description ?? '');
    setEditing(true);
  };

  const changed =
    name.trim() !== (data?.name ?? '') || description.trim() !== (data?.description ?? '');
  const canSave = name.trim().length > 0 && changed && !isPending;

  const save = (e: React.FormEvent) => {
    e.preventDefault();
    if (!data || !canSave) return;
    mutate(
      {
        projectId: data.projectId,
        name: name.trim(),
        description: description.trim(),
        outputSafetyReviewEnabled: data.outputSafetyReviewEnabled,
      },
      { onSuccess: () => setEditing(false) }
    );
  };

  return (
    <Card size="3" style={{ width: '100%' }}>
      <Flex direction="column" gap="4">
        <Flex justify="between" align="center">
          <Heading size="4">Details</Heading>
          {!editing && (
            <Button variant="soft" size="2" onClick={startEdit} disabled={isLoading || !data}>
              <Pencil size={14} /> Edit
            </Button>
          )}
        </Flex>

        {editing ? (
          <form onSubmit={save}>
            <Flex direction="column" gap="3">
              <Flex direction="column" gap="1">
                <Text as="label" size="2" weight="medium" htmlFor="project-name">Project name</Text>
                <TextField.Root
                  id="project-name"
                  value={name}
                  maxLength={100}
                  onChange={(e) => setName(e.target.value)}
                  color={name.trim() ? undefined : 'red'}
                />
                {!name.trim() && <Text size="1" color="red">Name is required.</Text>}
              </Flex>
              <Flex direction="column" gap="1">
                <Text as="label" size="2" weight="medium" htmlFor="project-description">
                  Description / project context
                </Text>
                <TextArea
                  id="project-description"
                  value={description}
                  rows={4}
                  resize="vertical"
                  placeholder="What is this project about? What are the traces for?"
                  onChange={(e) => setDescription(e.target.value)}
                />
              </Flex>
              <Flex gap="2" justify="end">
                <Button type="button" variant="soft" color="gray" onClick={() => setEditing(false)}>
                  Cancel
                </Button>
                <Button type="submit" disabled={!canSave} loading={isPending}>
                  Save
                </Button>
              </Flex>
            </Flex>
          </form>
        ) : (
          <Flex direction="column" gap="3">
            <Flex direction="column" gap="1">
              <Text size="1" color="gray" weight="medium">PROJECT NAME</Text>
              <Skeleton loading={isLoading}>
                <Text size="3" weight="medium">{data?.name ?? 'Unnamed project'}</Text>
              </Skeleton>
            </Flex>
            <Flex direction="column" gap="1">
              <Text size="1" color="gray" weight="medium">DESCRIPTION</Text>
              <Skeleton loading={isLoading}>
                <Text size="3" color={data?.description ? undefined : 'gray'}>
                  {data?.description || 'No description yet.'}
                </Text>
              </Skeleton>
            </Flex>
          </Flex>
        )}

        <Separator size="4" />

        <Flex justify="between" align="center" gap="4">
          <Flex direction="column" gap="1">
            <Text as="label" size="2" weight="medium" htmlFor="output-safety-review">
              Run additional safety reviews
            </Text>
            <Text size="1" color="gray">
              {data?.outputSafetyReviewEnabled
                ? 'On. Axial-code outputs and Judge reasoning get an extra LLM review; this may consume additional credits.'
                : 'Off by default. No extra review requests are made.'}
            </Text>
            {isError && (
              <Text size="1" color="red" role="alert">
                Could not save. Please try again.
              </Text>
            )}
          </Flex>
          <Switch
            id="output-safety-review"
            aria-label="Run additional safety reviews"
            checked={data?.outputSafetyReviewEnabled ?? false}
            disabled={isLoading || !data || isPending}
            onCheckedChange={(enabled) => {
              if (!data) return;
              mutate({
                projectId: data.projectId,
                name: data.name,
                description: data.description,
                outputSafetyReviewEnabled: enabled,
              });
            }}
          />
        </Flex>
      </Flex>
    </Card>
  );
}