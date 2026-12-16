import { Card, Flex, Grid, Heading, Separator, Text } from '@radix-ui/themes';
import { useNavigate } from 'react-router';
import ObjectCounterBox from '../../../../shared/components/ObjectCounterBox.tsx';
import AxialCodeDonutChart from '../../../../shared/components/AxialCodeDonutChart.tsx';
import { useGetProject } from '../../hooks/useGetProject.ts';
import BarChartStat from './Components/BarChartStats.tsx';
import { useProjectStatistics } from '../../hooks/useProjectStatistics.ts';

interface ProjectAnalyticsCardProps {
  readonly projectId: string;
}

export default function ProjectAnalyticsCard({ projectId }: ProjectAnalyticsCardProps) {
  const navigate = useNavigate();
  const { data: project, isLoading: isProjectLoading } = useGetProject(projectId);
  const { data: stats, isLoading: isStatsLoading } = useProjectStatistics(projectId);

  const isLoading = isProjectLoading || isStatsLoading;

  const projectVersionCount = project?.versions?.length ?? 0;

  const traceTotalPerVersionChartData = Object.entries(stats?.versionTotalTraceCount ?? {}).map(
    ([name, count]) => ({ key: name, value: count })
  );

  const allAxialCodes = Object.values(stats?.versionAxialCodes ?? {}).flat();
  const largestAxialCode = allAxialCodes.reduce(
    (max, code) => (code.openCodeCount > (max?.openCodeCount ?? 0) ? code : max),
    allAxialCodes[0]
  );

  const latestVersionWithCodes = project?.versions
    .slice()
    .reverse()
    .find((v) => (stats?.versionAxialCodes[v.name] ?? []).length > 0);
  const latestVersionAxialCodes =
    latestVersionWithCodes && stats
      ? (stats.versionAxialCodes[latestVersionWithCodes.name] ?? [])
      : [];

  const sortedAxialCodes = [...latestVersionAxialCodes].sort(
    (a, b) => b.openCodeCount - a.openCodeCount
  );

  return (
    <Card size="3" style={{ width: '100%' }}>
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
        <Grid columns={{ initial: '2', md: '3' }} gap="3" mb="5">
          <ObjectCounterBox
            label="Total Versions"
            value={projectVersionCount}
            loading={isProjectLoading}
          />
          <ObjectCounterBox
            label="Total Traces"
            value={stats?.totalTraceCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Total Open codes"
            value={stats?.totalOpenCodeCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Total Axial codes"
            value={stats?.totalAxialCodeCount ?? 0}
            loading={isLoading}
          />
          <ObjectCounterBox
            label="Avg open codes per axial code"
            value={
              allAxialCodes.length > 0
                ? (
                    allAxialCodes.reduce((sum, code) => sum + code.openCodeCount, 0) /
                    allAxialCodes.length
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

        <Separator size="4" mb="5" />

        {/* Row 3: Charts */}
        <Flex direction="column" gap="5">
          {traceTotalPerVersionChartData.length > 1 && (
            <BarChartStat
              data={traceTotalPerVersionChartData}
              title="Trace Total per Version"
              subtitle="Bar height = trace count per version."
              loading={isLoading}
            />
          )}

          {sortedAxialCodes.length > 0 && (
            <Flex direction="column" gap="3">
              <Flex justify="between" align="baseline">
                <Heading size="3">Axial code distribution</Heading>
                <Text size="1" color="gray">
                  Share of open codes · {latestVersionWithCodes?.name} · click a slice to open it
                </Text>
              </Flex>
              <AxialCodeDonutChart
                codes={sortedAxialCodes}
                onSelect={(label) => {
                  if (!latestVersionWithCodes) return;
                  navigate(
                    `/projects/${projectId}/versions/${latestVersionWithCodes.versionId}/axial-code?code=${encodeURIComponent(label)}`
                  );
                }}
              />
            </Flex>
          )}
        </Flex>
      </Flex>
    </Card>
  );
}