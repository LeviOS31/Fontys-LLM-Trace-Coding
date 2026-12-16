import { Card, Flex, Grid, Heading, Separator, Text } from '@radix-ui/themes';
import { useNavigate } from 'react-router';
import ObjectCounterBox from '../../../shared/components/ObjectCounterBox.tsx';
import AxialCodeDonutChart from '../../../shared/components/AxialCodeDonutChart.tsx';
import { useVersionStatistics } from '../hooks/useVersionStatistics.ts';

interface StatisticsOverviewCardProps {
  readonly projectId: string;
  readonly projectVersionId: string;
}

export default function StatisticsOverviewCard({
  projectId,
  projectVersionId,
}: StatisticsOverviewCardProps) {
  const navigate = useNavigate();
  const { data, isLoading } = useVersionStatistics(projectId, projectVersionId);

  const largestAxialCode = data?.versionAxialCodes.reduce(
    (max, code) => (code.openCodeCount > (max?.openCodeCount ?? 0) ? code : max),
    data.versionAxialCodes[0]
  );

  const sortedAxialCodes = [...(data?.versionAxialCodes ?? [])].sort(
    (a, b) => b.openCodeCount - a.openCodeCount
  );

  return (
    <Card size="2" style={{ width: '100%' }}>
      <Flex direction="column">
        {/* Row 1: Title */}
        <Flex
          direction={{ initial: 'column', sm: 'row' }}
          align={{ initial: 'start', sm: 'center' }}
          justify="between"
          width="100%"
          mb="3"
        >
          <Heading size="4">Statistics</Heading>
        </Flex>

        {/* Row 2: Counters */}
        <Grid columns={{ initial: '2', md: '3', lg: '5' }} gap="3" mb="5">
          <ObjectCounterBox
            label="Total Traces"
            value={data?.versionTraceCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Total Open codes"
            value={data?.versionOpenCodeCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Total Axial codes"
            value={data?.versionAxialCodeCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Avg open codes per axial code"
            value={
              data && data.versionAxialCodes.length > 0
                ? (
                    data.versionAxialCodes.reduce((sum, code) => sum + code.openCodeCount, 0) /
                    data.versionAxialCodes.length
                  ).toFixed(1)
                : 0
            }
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Largest Axial Code"
            value={largestAxialCode?.label ?? '—'}
            loading={isLoading}
          />
        </Grid>

        {sortedAxialCodes.length > 0 && (
          <>
            <Separator size="4" mb="5" />

            {/* Row 3: Chart */}
            <Flex direction="column" gap="3" mb="2">
              <Flex justify="between" align="baseline">
                <Heading size="3">Axial code distribution</Heading>
                <Text size="1" color="gray">
                  Share of open codes · click a slice to open it
                </Text>
              </Flex>
              <AxialCodeDonutChart
                codes={sortedAxialCodes}
                onSelect={(label) =>
                  navigate(
                    `/projects/${projectId}/versions/${projectVersionId}/axial-code?code=${encodeURIComponent(label)}`
                  )
                }
              />
            </Flex>
          </>
        )}
      </Flex>
    </Card>
  );
}