import { Card, Flex, Heading, Skeleton, Switch, Text } from '@radix-ui/themes';
import { useGetProject } from '../hooks/useGetProject.ts';
import { useEditProject } from '../hooks/useEditProject.ts';

interface Props {
  readonly projectId: string;
}

export default function ProjectDetailsCard({ projectId }: Props) {
  const { data, isLoading } = useGetProject(projectId);
  const { mutate, isPending, isError } = useEditProject();

  return (
    <Card size="2" style={{ width: '100%' }}>
      <Flex direction="column">
        {/* Row 1: Title */}
        <Flex
          direction={{ initial: 'column', sm: 'row' }}
          align={{ initial: 'start', sm: 'center' }}
          justify="between"
          width="100%"
          mb="2"
        >
          <Heading size="4">Details</Heading>
        </Flex>

        {/* Row 2: Project Name */}
        <Flex direction="column" gap="0" mt="2">
          <Text as="label" size="2" weight="light">
            Project Name
          </Text>
          <Text size="3" weight="regular">
            <Skeleton loading={isLoading}>{data?.name ?? 'Unnamed project'}</Skeleton>
          </Text>
        </Flex>

        {/* Row 3: Description */}
        <Flex direction="column" gap="0" mt="2">
          <Text as="label" size="2" weight="light">
            Description
          </Text>
          <Text size="3" weight="regular">
            <Skeleton loading={isLoading}>{data?.description ?? 'No description'}</Skeleton>
          </Text>
        </Flex>

        <Flex
          direction={{ initial: 'column', sm: 'row' }}
          align={{ initial: 'start', sm: 'center' }}
          justify="between"
          gap="2"
          mt="4"
        >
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
                Could not save this setting. Please try again.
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
